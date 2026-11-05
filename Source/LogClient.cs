using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RimWorld;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 에러 로그 분석 — 동의 이후에만 동작한다. 전송 전 개인정보 마스킹/절단을 거친다.
    public static class LogClient
    {
        static bool busy;

        public static void Start()
        {
            if (busy) return;
            if (!ModlangConsent.Ensure()) return;

            string path = UnityEngine.Application.consoleLogPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                Messages.Message("ModlangLogNoFile".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            string raw;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(fs, Encoding.UTF8))
                {
                    raw = reader.ReadToEnd();
                }
            }
            catch (Exception e)
            {
                Messages.Message("ModlangLogNoFile".Translate(), MessageTypeDefOf.RejectInput, false);
                Log.Warning("[modLang] failed to read log: " + e);
                return;
            }

            string text = LogMask.Truncate(raw);
            int count;
            string masked = LogMask.Mask(text, out count);

            Find.WindowStack.Add(new Dialog_ModlangLogPreview(masked, count));
        }

        public static void Send(string maskedText)
        {
            busy = true;
            try
            {
                string body = "{\"text\":\"" + MiniJson.Escape(maskedText) + "\"}";
                ModlangRequests.Post("/v1/logs/analyze", body, OnResponse, 60);
            }
            catch (Exception e)
            {
                busy = false;
                Messages.Message("ModlangLogFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                Log.Warning("[modLang] failed to send log: " + e);
            }
        }

        static void OnResponse(UnityWebRequest req)
        {
            try
            {
                if (req.result == UnityWebRequest.Result.Success)
                {
                    var dict = MiniJson.Parse(req.downloadHandler != null ? req.downloadHandler.text : null) as Dictionary<string, object>;
                    if (dict == null)
                    {
                        Messages.Message("ModlangLogFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    Find.WindowStack.Add(new Dialog_ModlangLogResult(dict));
                }
                else
                {
                    if (req.responseCode == 413)
                        Messages.Message("ModlangLogTooBig".Translate(), MessageTypeDefOf.RejectInput, false);
                    else
                        Messages.Message("ModlangLogFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                }
            }
            finally
            {
                busy = false;
            }
        }
    }
}
