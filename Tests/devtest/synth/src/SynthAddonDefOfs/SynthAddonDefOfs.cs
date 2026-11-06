using RimWorld;
using Verse;
namespace SynthAddonDefOfs
{
    // 같은 모드의 두 번째 어셈블리 — 첫 어셈블리의 형식을 DefOf 필드로 쓴다.
    // 순서가 틀리면 RebindAllDefOfs 가 이 필드 형식을 풀다가 예외를 던지고(잡히지 않음), 게임이 모드 목록을 초기화한다.
    [DefOf]
    public static class SynthAddonDefOf
    {
        public static SynthAddon.SynthAddonDef SynthAddonThing;
        static SynthAddonDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(SynthAddonDefOf)); }
    }
}
