using Verse;
namespace SynthAddon
{
    // 기반 모드의 형식을 상속 — 기반 어셈블리보다 먼저 로드되면 GetTypes 가 실패해 이 어셈블리는 버려진다.
    public class SynthAddonDef : SynthBase.SynthBaseDef { public int extra; }
}
