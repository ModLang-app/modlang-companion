using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// UnityWebRequest 완료 여부를 매 프레임 확인하고 결과를 콜백으로 넘기는 폴러.
    /// 한 번에 하나만 처리하고, 나머지는 큐에 넣어 순서대로 보낸다.
    public class ModlangPoller : MonoBehaviour
    {
        class Job
        {
            public UnityWebRequest Request;
            public UnityWebRequestAsyncOperation Operation;
            public Action<UnityWebRequest> Callback;
        }

        readonly Queue<Job> queue = new Queue<Job>();
        Job current;

        static ModlangPoller instance;

        public static ModlangPoller GetOrCreate()
        {
            if (instance != null) return instance;

            var go = new GameObject("ModlangPoller");
            UnityEngine.Object.DontDestroyOnLoad(go);
            instance = go.AddComponent<ModlangPoller>();
            return instance;
        }

        /// 요청을 큐에 넣는다. 완료(성공·실패 모두) 시 callback(req) 이 호출되고, 그 뒤 요청은 정리된다.
        public static void Enqueue(UnityWebRequest req, UnityWebRequestAsyncOperation op, Action<UnityWebRequest> callback)
        {
            var poller = GetOrCreate();
            poller.queue.Enqueue(new Job { Request = req, Operation = op, Callback = callback });
        }

        void Update()
        {
            if (current != null)
            {
                if (current.Operation != null && !current.Operation.isDone) return;

                var job = current;
                current = null;
                try
                {
                    if (job.Callback != null) job.Callback(job.Request);
                }
                catch (Exception e)
                {
                    Log.Error("[modLang] request callback failed: " + e);
                }
                finally
                {
                    try { job.Request.Dispose(); } catch { }
                }
                return;
            }

            if (queue.Count == 0) return;
            current = queue.Dequeue();
        }
    }
}
