# modLang 동반 모드 — 설계 v0 (2026-11-05)

처음부터 새로 작성한다(원작자 번역 코어의 코드는 쓰지 않는다 — 오너 2026-11-05). 정책: `~/volume/modlang/pipeline/docs/POSITIONING.md`.

## 원칙
- 모드 안에 광고·후원 요청·외부 홍보 문구를 넣지 않는다(EULA).
- 서버로 무엇이든 보내기 전에 **동의 화면**을 띄운다. 동의 전에는 네트워크 호출 0건.
- 보내는 것은 최소: 모드 목록은 packageId 만, 로그는 보내기 전에 사용자 경로(`/home/<이름>`, `C:\Users\<이름>`)를 가린다. Steam ID 는 보내지 않는다.
- 서버 주소는 설정값(기본: 공개 API). 번역·LLM 호출은 동반 모드에 없다(개인 번역 모드는 v2 에서 사용자 키로 따로).

## v0 범위
1. 모드 설정 화면(동의 상태·서버 주소·[점검] 버튼).
2. 동의 창: 무엇을 보내는지·보관 기간·철회 방법 — 동의/거절, 기록은 모드 설정에 저장.
3. [점검]: 활성 모드 packageId 목록을 POST /v1/check 로 보내 결과 창(모드별 한글화 상태)을 띄운다.
4. 로딩 완료 시 한 줄 로그(`[modLang] ready`) — 서버 로딩 검증기의 측정용 모드와 같은 시점.

## v1 범위 (2026-11-05)

### 공통
- 모든 네트워크 호출은 동의(`Settings.consented && consentVersion == CONSENT_VERSION`) 이후에만 일어난다. 아니면 동의 창만 띄운다.
- 요청은 `ModlangPoller` 큐를 통해 하나씩 보내고, 완료(성공·실패)는 `Action<UnityWebRequest>` 콜백으로 처리한다.

### 번역 받기 (`Source/PackInstaller.cs`)
1. POST `/v1/check` — 활성 모드 packageId 목록(v0 점검과 같은 본문을 재사용).
2. 응답 items 중 `korean == "published"` 인 `slug` 만 모은다. 없으면 "받을 번역이 없습니다".
3. POST `/v1/pack.json` `{"slugs":[...]}` → `{"package_id","folder","included":[..],"files":{path: text}}`.
4. 경로 검증: 상대 경로, 슬래시(`/`)만, `..` 없음, `:` 없음, 그리고 `About/About.xml` 이거나 `Languages/` 로 시작, 또는 `LICENSE_ATTRIBUTION/<이름>.txt`(한 단계·`.txt` 만 — 원작 출처·라이선스 안내, 결정 0042). 하나라도 어긋나면 설치 중단(`PackLogic.IsSafePackPath`, 단위 시험 `PackLogicTests`).
   - 받기 전에 지금 설치된 팩(About.xml `loadAfter`)과 `/v1/check` 를 견줘, 팩에 든 모드가 이제 배포 중단이면 이유(`withheld_reason`)와 함께 창으로 알린다. [계속]일 때만 팩 폴더를 새 판으로 바꾸고, [나중에]면 파일을 그대로 둔다. 점검 창도 같은 수를 한 줄로 보여 준다.
5. 대상은 `GenFilePaths.ModsFolderPath/modLang_Korean_Pack`. 이미 있으면 `About/About.xml` 에 `<packageId>modlang.koreanpack</packageId>` 가 있을 때만 지운다. 아니면 "같은 이름의 다른 폴더가 있어 설치하지 않았습니다".
6. 파일은 UTF-8(BOM 없음)로 쓴다. 그 뒤 `ModLister.RebuildModList()` → `ModsConfig.SetActive("modlang.koreanpack", true)` → `ModsConfig.Save()` → 재시작/나중에 안내(설치한 모드 수 표시).

### 정렬 제안 (`Source/SortClient.cs`)
1. POST `/v1/sort` `{"package_ids":[...현재 로드 순서...]}`.
2. 응답 `{"order","unknown","incompatible":[[a,b]..],"missing_deps":{id:[..]},"cycles","unsupported"}`.
3. `Dialog_ModlangSortPreview`(스크롤): 순서가 바뀌는 모드 수, 비호환 쌍, 빠진 의존 모드, 1.6 미지원, 등록 안 된 모드, 순환 의존. [적용]/[닫기].
4. 적용: `order` 중 현재 활성인 것만 남기고, `order` 에 없는 활성 모드는 뒤에 붙여 `ModsConfig.SetActiveToList(...)` → `ModsConfig.Save()` → 재시작 안내.

### 데이터
서버로 보내는 것은 활성 모드의 packageId 목록(과 번역팩 요청 시 공개된 slug 목록)뿐이다. 개인정보·로그·Steam ID 는 보내지 않는다.

## v1 이후
(v2 에서 구현됨 — 아래 참조)

## v2 범위 (2026-11-05)

### 공통
- 기본 서버는 `https://modlang.app` 이다. 옛 자리표시자 `api.modlang.invalid` 는 자동으로 교체한다.
- `CONSENT_VERSION` 을 `2026-11-05b` 로 올려 재동의를 받는다.
- 설정 창은 구역별(서버/모드 목록/오류 로그/원작자/개인 번역) 스크롤 구조로 한다.
- 링크 열기는 동의가 필요 없다(`ModlangLinks`). `https` 또는 로컬호스트만 허용하고, slug 는 `EscapeDataString` 으로 처리한다.

### 데이터 규칙
| 흐름 | 보내는 것 | 시점·조건 |
| --- | --- | --- |
| ① 모드 목록 확인·번역팩·정렬 | 활성 packageId 와 요청한 slug 만 | 동의 후 |
| ② 오류 로그 분석 | 가린 로그 본문 | 사용자가 [보내기]를 눌렀을 때만 |
| ③ 개인 번역 | 사용자 자신의 AI 서비스로만 전송(modLang 으로는 가지 않음) | 사용자 키 설정 시 |

- ② 오류 로그 분석: 사용자가 버튼을 눌렀을 때만 `Player.log` 를 읽는다(`FileShare.ReadWrite|Delete`). 290만 자를 초과하면 앞 2만 자 + 뒤 290만 자만 취한다. 내 PC에서 `C:\Users\<user>\`, `/home/<user>/`, `/Users/<user>/`, SteamID64→`<steamid>` 로 가린 뒤 미리보기(크기·가린 건수·앞 40줄)를 확인하고 [보내기]로만 `POST /v1/logs/analyze`(제한시간 60초)를 호출한다. 서버는 로그를 저장하지 않고 IP 해시만 1시간 보관한다. 결과 창에는 요약·오류 묶음·의심 모드·사전 링크·웹 분석 페이지를 표시한다.
- ③ 개인 번역: 사용자가 고른 제공자의 키(OpenAI 호환 외 Anthropic·Gemini·Azure 포함, `https` 또는 로컬호스트)를 쓴다. 모드의 영어 문장은 그 AI 서비스로만 가고 modLang 으로는 가지 않는다. 키는 모드 설정 파일에 평문으로 저장하며 경고를 표시한다. 용어집 `GET /v1/glossary` 는 동의했을 때만 호출하고, 실패해도 계속 진행한다.

### 개인 번역 동작
- 추출: Keyed 전체와 DefInjected 는 단일 문자열 필드만 대상으로 한다. 목록 필드(`fullListTranslation` 포함)는 순서·개수 불일치 위험이 있어 v2 에서는 건너뛴다. 이미 한국어가 있는 키는 제외한다.
- 요청: 40개씩 순차 요청하고, 실패하면 10개 단위로 1회 재시도한다.
- 검증: `{..}`/`[..]` 자리표시자 집합이 원문과 다르면 그 번역은 버린다.
- 결과: 별도 로컬 모드 `Mods/modLang_Personal_<id>`(packageId `modlang.personal.<id>`, loadAfter 원본, 언어 폴더 `Korean (한국어)`)로 임시 폴더에 쓴 뒤 교체한다(우리 packageId 인 폴더만 지움). 활성화 후 재시작을 안내한다. 개인용이며 업로드·배포를 금지한다.

### 시험
- 순수 로직(`Source/Pure.cs`, Unity 의존 없음)을 `Tests/`(net8 콘솔, `dotnet run`)로 검증한다.
- `verify.sh` 가 게임 로딩 전에 실행한다.
- `/v1` 응답 계약(T-022): `Tests/Samples/*.json` 은 web 골든 시험이 pipeline 의 실제 게시 코드로 만든 스냅샷에서 뽑은 응답이다. `Tests/ContractSampleTests.cs` 가 실제 파싱 코드(`MiniJson`·`SortResult`(`Source/SortLogic.cs`)·`PackLogic`·`CompatPatchLogic`·`Readiness17Logic`·`UserReport`)로 읽는다. web 응답 모양이 바뀌면 web 시험이 먼저 실패한다 — `Tests/Samples/regen.sh` 로 다시 만들고 이 시험을 돌린다. 스키마 정본은 `../pipeline/docs/contracts/v1/`.

## v2.1 개인 번역 제공자 (2026-11-05 조사 기준, 바뀔 수 있음)

v2.1은 개인 번역에 쓸 제공자를 프리셋으로 고르게 한다. 아래 표는 `Source/LlmProviders.cs`의 전체 프리셋이고, 어댑터는 openai / anthropic / gemini / azure 4종이다. Ollama·LM Studio·직접 입력은 openai 어댑터를 사용하며, 기본값은 무료 제공자 `gemini`다.

| id | 이름 | 어댑터 | 기본 주소 | 기본 모델 | 무료 | 하루 한도(대략) | 배치 | 최소 간격 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| gemini | Google Gemini (무료, 하루 약 수백~1,500회) | gemini | https://generativelanguage.googleapis.com | gemini-2.5-flash | 예 | 약 1,000회/일(프로젝트별 다름) | 80 | - |
| groq | Groq (무료, 하루 약 1,000회·토큰 20만) | openai | https://api.groq.com/openai/v1 | openai/gpt-oss-120b | 예 | 약 1,000회/일, 20만 토큰/일 | 40 | 2.5초 |
| openrouter | OpenRouter 무료 모델 (무료, 하루 50회 · $10 충전 이력 있으면 1,000회) | openai | https://openrouter.ai/api/v1 | deepseek/deepseek-chat-v3-0324:free | 예 | 50회/일($10 충전 이력 시 1,000회) | 40 | 3.2초 |
| github | GitHub Models (무료, 계정별 한도) | openai | https://models.github.ai/inference | openai/gpt-4.1-mini | 예 | 미확인 | 40 | - |
| mistral | Mistral (무료 체험 요금제, 한도 미확인) | openai | https://api.mistral.ai/v1 | mistral-small-latest | 예 | 미확인 | 40 | - |
| cerebras | Cerebras (체험 크레딧 — 상시 무료 아님) | openai | https://api.cerebras.ai/v1 | gpt-oss-120b | 아니오 | - | 40 | - |
| deepseek | DeepSeek (유료) | openai | https://api.deepseek.com/v1 | deepseek-chat | 아니오 | - | 40 | - |
| openai | OpenAI (유료) | openai | https://api.openai.com/v1 | gpt-4.1-mini | 아니오 | - | 40 | - |
| anthropic | Anthropic Claude (유료) | anthropic | https://api.anthropic.com | claude-haiku-5-5 | 아니오 | - | 40 | - |
| xai | xAI Grok (유료) | openai | https://api.x.ai/v1 | grok-3-mini | 아니오 | - | 40 | - |
| together | Together AI (유료) | openai | https://api.together.xyz/v1 | meta-llama/Llama-3.3-70B-Instruct-Turbo | 아니오 | - | 40 | - |
| fireworks | Fireworks AI (유료) | openai | https://api.fireworks.ai/inference/v1 | accounts/fireworks/models/llama-v3p3-70b-instruct | 아니오 | - | 40 | - |
| perplexity | Perplexity (유료) | openai | https://api.perplexity.ai | sonar | 아니오 | - | 40 | - |
| moonshot | Moonshot Kimi (유료) | openai | https://api.moonshot.ai/v1 | kimi-k2-0905-preview | 아니오 | - | 40 | - |
| zhipu | Zhipu GLM (유료) | openai | https://open.bigmodel.cn/api/paas/v4 | glm-4.5-flash | 아니오 | - | 40 | - |
| qwen | Alibaba Qwen / DashScope (유료) | openai | https://dashscope-intl.aliyuncs.com/compatible-mode/v1 | qwen-plus | 아니오 | - | 40 | - |
| upstage | Upstage Solar (유료, 한국) | openai | https://api.upstage.ai/v1 | solar-pro2 | 아니오 | - | 40 | - |
| cohere | Cohere (유료) | openai | https://api.cohere.ai/compatibility/v1 | command-a-03-2025 | 아니오 | - | 40 | - |
| huggingface | Hugging Face Inference (유료/크레딧) | openai | https://router.huggingface.co/v1 | meta-llama/Llama-3.3-70B-Instruct | 아니오 | - | 40 | - |
| nvidia | NVIDIA NIM (체험 크레딧) | openai | https://integrate.api.nvidia.com/v1 | meta/llama-3.3-70b-instruct | 아니오 | - | 40 | - |
| azure | Azure OpenAI (유료) | azure | - | - | 아니오 | - | 40 | - |
| ollama | Ollama (내 PC, 무료·무제한) | openai | http://localhost:11434/v1 | qwen2.5:7b | 예(로컬) | 무제한(내 PC) | 20 | - |
| lmstudio | LM Studio (내 PC, 무료·무제한) | openai | http://localhost:1234/v1 | - | 예(로컬) | 무제한(내 PC) | 20 | - |
| custom | 직접 입력 (OpenAI 호환 주소) | openai | - | - | 아니오 | - | 40 | - |

- openai: `POST {base}/chat/completions`; 키가 있으면 `Authorization: Bearer {key}`; 본문은 `TransUtil.BuildRequestJson(model, system, pairs)`(OpenAI Chat Completions 형식); 응답은 `choices[0].message.content`; 모델 목록은 `GET {base}/models`.
- anthropic: `POST {base}/v1/messages`; `x-api-key: {key}`, `anthropic-version: 2023-06-01`; 본문은 `BuildAnthropicBody(model, system, user)`(`model`, `system`, `messages`, `max_tokens: 8192`); 응답은 `content[0].text`; 모델 목록은 `GET {base}/v1/models`(같은 헤더).
- gemini: `POST {base}/v1beta/models/{model}:generateContent`(모델명의 `models/` 접두사 제거); `x-goog-api-key: {key}`; 본문은 `BuildGeminiBody(system, user)`(`systemInstruction`, `contents`); 응답은 `candidates[0].content.parts[0].text`; 모델 목록은 `GET {base}/v1beta/models`(같은 키 헤더).
- azure: `POST {base}/openai/deployments/{model}/chat/completions?api-version={version}`(모델=배포 이름, 기본 api-version `2024-10-21`); `api-key: {key}`; 본문은 OpenAI 형식; 응답은 `choices[0].message.content`; 모델 목록은 `GET {base}/openai/models?api-version={version}`.

- 설정 저장: 제공자별 키·주소·모델을 사전으로 저장한다. v2 필드 이전은 기존 주소에 `api.deepseek.com` 이 있으면 `deepseek`, 아니면 `custom`으로 매핑한다.
- 하루 사용량: 제공자별 로컬 날짜 기준 요청 수·토큰을 기록한다. 응답에 사용량 필드가 없으면 글자수/3으로 추정한다.
- 확인 창 예상: 요청 수 = ceil(문장 수 / 배치). 오늘 남은 양을 함께 보여 주고, 남은 양으로 끝나면 '오늘 안에 끝남', 아니면 '오늘 한도로는 약 n%만'을 표시한다.
- 429 처리: 최대 3회 지수 백오프하고 Retry-After를 존중한다. 하루 한도 또는 402는 즉시 멈춘다. 관측한 한도를 기록하고, 진행분을 저장한 뒤 일부 모드만 작성한다.
- 이어서/처음부터: 캐시는 `GenFilePaths.ConfigFolderPath/modLang/personal/<packageId>.json`. 항목 키는 `Kind|File|Key` + 원문 해시(FNV-1a)이며, 원문이 바뀐 항목은 다시 번역한다.
- 페이싱: groq 2.5초, openrouter 무료 3.2초 간격을 둔다.

### 한계
- Vertex·Bedrock 은 서명이 필요해 직접 지원하지 않는다(OpenRouter·LiteLLM 중계).
- 모든 제공자 호출은 실제 키로 검증하지 못했고 모델 이름은 낡을 수 있으며, '모델 목록 불러오기'로 고른다.
- 무료 한도 수치는 조사 기준 근사치다.

## 모드 목록 창 (2026-11-14, T-132 — 결정 0048)
별도 관리 모드 대신 동반 모드 안 「모드 목록」 창. 명세·단계·미확인은 `docs/MODLIST_MANAGER.md`. 기존 원칙(바닐라 화면 Harmony 없음, 의존 0, 쓰기 전 백업, 다른 관리 도구가 켜져 있으면 ModsConfig 안 씀)은 그대로.

## 직접 배포·새 판 알림 (2026-12-02, T-165 — 오너 결정: MIT·GitHub Release zip·새 판 알림·나중에 Steam 이전)
- 배포물: `tools/make_release.sh` → `dist/modLang-companion-<판>.zip`(+`.sha256`). zip 안 `modLang_Companion/` 에 About(About.xml·Preview.png)·`1.6/Assemblies/ModlangCompanion.dll`·Languages·LICENSE·THIRD_PARTY_NOTICES.md·README.md 만(pdb·소스 없음). 결정적(이름순·마지막 커밋 시각).
- 판: `About.xml` `modVersion` = `UpdateCheckLogic.CurrentVersion`(단위 시험·스크립트가 확인). 사용자에게 보이는 판을 바꿀 때 둘 다 올린다.
- 새 판 알림(`UpdateCheckClient`·`UpdateCheckLogic`): 조건 = 동의(`ModlangConsent.Granted`) + 창작마당 설치본 아님(`ModMetaData.OnSteamWorkshop`, 모르면 묻지 않음) + 한 실행에 한 번. 시점 = 시작(`LongEventHandler.ExecuteWhenFinished`) 또는 설정 주요 기능 탭을 그릴 때(시작 때 동의 전이었던 경우). 요청 = `GET /v1/companion/latest`(본문 없음, 10초). 동의 전에는 동의 창도 띄우지 않는다(Readiness17 과 같은 규칙).
- 응답 `{schema:1, version, url, published_at}` — 판 비교는 내 PC 에서(숫자 판, `v` 허용, 4자리까지, 못 읽으면 알리지 않음). 링크는 https `github.com/ModLang-app/…`·`modlang.app` 또는 설정한 서버 주소와 같은 스킴·호스트·포트만, 사용자 정보(@) 거부, 열기 직전에 다시 검사. 실패·404·이상한 응답은 조용히.
- 표시: 설정 주요 기능 탭 상태 줄 아래 한 줄 + [내려받기 쪽 열기]. 창·Messages 없음(EULA 행동 유도 금지와 맞춰 기능 안내만).
- 서버: web `companion_release.py` — 자료는 패키지 안 `companion_latest.json`(배포 전 `version: null` → 404). 계약 `../pipeline/docs/contracts/v1/companion_latest.response.schema.json`.
