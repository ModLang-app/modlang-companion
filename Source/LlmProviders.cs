using System.Collections.Generic;

public enum LlmAdapter { OpenAi, Anthropic, Gemini, Azure }
public enum LlmGroup { Free = 0, Paid = 1, Local = 2, Custom = 3 }

public class LlmPreset {
    public string Id;
    public string Name;
    public LlmAdapter Adapter;
    public LlmGroup Group;
    public string BaseUrl;
    public string DefaultModel;
    public bool Free;
    public bool NeedsKey = true;
    public string QuotaNote;
    public string Privacy;
    public int? Rpd;
    public int? Tpd;
    public int Batch = 40;
    public double MinIntervalSec;
    public string SignupUrl;
    public List<KeyValuePair<string, string>> ExtraHeaders = new List<KeyValuePair<string, string>>();
}

public static class LlmProviders {
    public const string DefaultId = "gemini";
    public const string VertexBedrockHelp = "Vertex·Bedrock 은 OpenRouter 나 LiteLLM 같은 중계를 거쳐 '직접 입력'으로 쓰세요.";
    public const string AsOfNote = "2026-11 기준, 바뀔 수 있음";

    // 프리셋 생성 헬퍼. Free 는 Group 에서 파생. QuotaNote 에는 AsOfNote 를 덧붙인다.
    static LlmPreset P(string id, string name, LlmAdapter adapter, LlmGroup group, string baseUrl, string model,
        string signup = null, string quota = null, string privacy = null,
        int? rpd = null, int? tpd = null, int batch = 40, double minInterval = 0,
        bool needsKey = true, List<KeyValuePair<string, string>> headers = null) {
        return new LlmPreset {
            Id = id,
            Name = name,
            Adapter = adapter,
            Group = group,
            BaseUrl = baseUrl ?? "",
            DefaultModel = model ?? "",
            Free = group == LlmGroup.Free || group == LlmGroup.Local,
            NeedsKey = needsKey,
            QuotaNote = string.IsNullOrEmpty(quota) ? "" : quota + " (" + AsOfNote + ")",
            Privacy = privacy ?? "",
            Rpd = rpd,
            Tpd = tpd,
            Batch = batch,
            MinIntervalSec = minInterval,
            SignupUrl = signup ?? "",
            ExtraHeaders = headers ?? new List<KeyValuePair<string, string>>()
        };
    }

    public static readonly List<LlmPreset> All = new List<LlmPreset> {
        // ── 무료 ──
        P("gemini", "Google Gemini (무료, 하루 약 수백~1,500회)", LlmAdapter.Gemini, LlmGroup.Free,
            "https://generativelanguage.googleapis.com", "gemini-2.5-flash",
            signup: "https://aistudio.google.com/apikey",
            quota: "무료 한도는 프로젝트별로 다르며 AI Studio에서 확인하세요. 모델 목록 불러오기를 눌러 모델을 고르는 것을 권장합니다.",
            privacy: "구글은 무료 사용분을 서비스 개선에 쓸 수 있습니다(모드의 공개 문장만 보냅니다).",
            rpd: 1000, batch: 80),

        P("groq", "Groq (무료, 하루 약 1,000회·토큰 20만)", LlmAdapter.OpenAi, LlmGroup.Free,
            "https://api.groq.com/openai/v1", "openai/gpt-oss-120b",
            signup: "https://console.groq.com/keys",
            quota: "TPM 8,000 이라 요청을 작게 나눠 천천히 보냅니다.",
            rpd: 1000, tpd: 200000, batch: 40, minInterval: 2.5),

        P("openrouter", "OpenRouter 무료 모델 (무료, 하루 50회 · $10 충전 이력 있으면 1,000회)", LlmAdapter.OpenAi, LlmGroup.Free,
            "https://openrouter.ai/api/v1", "deepseek/deepseek-chat-v3-0324:free",
            signup: "https://openrouter.ai/keys",
            quota: "무료 모델은 이름이 :free 로 끝남",
            privacy: "무료 모델 제공사가 입력을 기록할 수 있습니다.",
            rpd: 50, batch: 40, minInterval: 3.2,
            headers: new List<KeyValuePair<string, string>> {
                new KeyValuePair<string, string>("HTTP-Referer", "https://modlang.app"),
                new KeyValuePair<string, string>("X-Title", "modLang Companion")
            }),

        P("github", "GitHub Models (무료, 계정별 한도)", LlmAdapter.OpenAi, LlmGroup.Free,
            "https://models.github.ai/inference", "openai/gpt-4.1-mini",
            signup: "https://github.com/settings/tokens",
            quota: "한도 미확인 — GitHub 문서 확인"),

        P("mistral", "Mistral (무료 체험 요금제, 한도 미확인)", LlmAdapter.OpenAi, LlmGroup.Free,
            "https://api.mistral.ai/v1", "mistral-small-latest",
            signup: "https://console.mistral.ai/api-keys"),

        // ── 유료 ──
        P("cerebras", "Cerebras (체험 크레딧 — 상시 무료 아님)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.cerebras.ai/v1", "gpt-oss-120b",
            signup: "https://cloud.cerebras.ai"),

        P("deepseek", "DeepSeek (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.deepseek.com/v1", "deepseek-chat",
            signup: "https://platform.deepseek.com/api_keys"),

        P("openai", "OpenAI (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.openai.com/v1", "gpt-4.1-mini",
            signup: "https://platform.openai.com/api-keys"),

        P("anthropic", "Anthropic Claude (유료)", LlmAdapter.Anthropic, LlmGroup.Paid,
            "https://api.anthropic.com", "claude-haiku-5-5",
            signup: "https://console.anthropic.com/settings/keys"),

        P("xai", "xAI Grok (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.x.ai/v1", "grok-3-mini",
            signup: "https://console.x.ai"),

        P("together", "Together AI (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.together.xyz/v1", "meta-llama/Llama-3.3-70B-Instruct-Turbo",
            signup: "https://api.together.ai/settings/api-keys"),

        P("fireworks", "Fireworks AI (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.fireworks.ai/inference/v1", "accounts/fireworks/models/llama-v3p3-70b-instruct",
            signup: "https://fireworks.ai/account/api-keys"),

        P("perplexity", "Perplexity (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.perplexity.ai", "sonar",
            signup: "https://www.perplexity.ai/settings/api"),

        P("moonshot", "Moonshot Kimi (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.moonshot.ai/v1", "kimi-k2-0905-preview",
            signup: "https://platform.moonshot.ai/console/api-keys"),

        P("zhipu", "Zhipu GLM (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://open.bigmodel.cn/api/paas/v4", "glm-4.5-flash",
            signup: "https://open.bigmodel.cn/usercenter/apikeys"),

        P("qwen", "Alibaba Qwen / DashScope (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://dashscope-intl.aliyuncs.com/compatible-mode/v1", "qwen-plus",
            signup: "https://bailian.console.alibabacloud.com"),

        P("upstage", "Upstage Solar (유료, 한국)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.upstage.ai/v1", "solar-pro2",
            signup: "https://console.upstage.ai/api-keys"),

        P("cohere", "Cohere (유료)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://api.cohere.ai/compatibility/v1", "command-a-03-2025",
            signup: "https://dashboard.cohere.com/api-keys"),

        P("huggingface", "Hugging Face Inference (유료/크레딧)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://router.huggingface.co/v1", "meta-llama/Llama-3.3-70B-Instruct",
            signup: "https://huggingface.co/settings/tokens"),

        P("nvidia", "NVIDIA NIM (체험 크레딧)", LlmAdapter.OpenAi, LlmGroup.Paid,
            "https://integrate.api.nvidia.com/v1", "meta/llama-3.3-70b-instruct",
            signup: "https://build.nvidia.com"),

        P("azure", "Azure OpenAI (유료)", LlmAdapter.Azure, LlmGroup.Paid,
            "", "",
            signup: "https://portal.azure.com",
            quota: "모델 칸에는 배포(deployment) 이름을 넣습니다."),

        // ── 로컬 ──
        P("ollama", "Ollama (내 PC, 무료·무제한)", LlmAdapter.OpenAi, LlmGroup.Local,
            "http://localhost:11434/v1", "qwen2.5:7b",
            quota: "무료·무제한, 내 PC 성능이 필요합니다.",
            batch: 20, needsKey: false),

        P("lmstudio", "LM Studio (내 PC, 무료·무제한)", LlmAdapter.OpenAi, LlmGroup.Local,
            "http://localhost:1234/v1", "",
            quota: "무료·무제한, 내 PC 성능이 필요합니다.",
            batch: 20, needsKey: false),

        // ── 직접 입력 ──
        P("custom", "직접 입력 (OpenAI 호환 주소)", LlmAdapter.OpenAi, LlmGroup.Custom,
            "", "",
            quota: "vLLM, LiteLLM 중계, 네이버 CLOVA Studio(OpenAI 호환) 등 OpenAI 형식을 따르는 주소면 됩니다.",
            needsKey: false)
    };

    public static LlmPreset Find(string id) {
        if (string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < All.Count; i++) {
            if (All[i].Id == id) return All[i];
        }
        return null;
    }

    public static LlmPreset Default { get { return Find(DefaultId); } }

    public static LlmPreset Resolve(string id) {
        return Find(id) ?? Default;
    }
}
