using System.Collections.Generic;
using UnityEngine;

namespace Improv.Characters.Sight
{
    /// <summary>
    /// 나를 향한 남의 시선을 잰다 (R-034a). 플레이어와 NPC가 같은 규칙으로 쓴다 (P-1).
    /// 내 눈에 그 사람이 보이고, 그 사람의 시선(Vision.GazeTarget)이 나일 때만 센다. 등 뒤의 시선은 모른다.
    /// 지나가다 잠깐 걸린 시선도 문턱 없이 남긴다. 그것을 신경 쓸지는 캐릭터(LLM)가 정한다.
    /// NPC는 보이는 사람 줄에 Describe를, 플레이어 화면은 Watchers를 눈 표시로 쓴다.
    /// </summary>
    [RequireComponent(typeof(Vision))]
    public class GazeAwareness : MonoBehaviour
    {
        // =====================================================================
        // #1. 설정값
        // =====================================================================

        [SerializeField] float checkInterval = 0.2f;   // 재는 간격 (게임 초)
        [SerializeField] float recentSeconds = 10f;    // 끝난 시선을 "방금"으로 기억하는 시간. O-021 [가정]
        [SerializeField] float glanceSeconds = 1.5f;   // 곁눈으로 이보다 짧게 봤으면 "흘끔". O-021 [가정]
        // 곁눈이 아닌 시선이 이보다 짧으면 지나가다 스친 것이라 적지 않는다. 2D 사이드뷰에선 걷기만 해도 앞사람이 시선에 걸려서다. O-021 [가정]
        [SerializeField] float noticeSeconds = 1f;

        // =====================================================================
        // #2. 상태
        // =====================================================================

        class Look
        {
            public float start, end;   // 게임 시각. end는 끝났을 때만
            public bool sidelong;      // 한 번이라도 곁눈이었나
            public bool told;          // Noticed를 이미 알렸나
            public bool oneSided;      // 내가 마주 보지 않는 사이에 본 적이 있나. 눈맞춤만이면 대화 중이라 "누가 날 본다"가 아니다
        }

        Vision eyes;
        SightTarget me;
        float nextCheck;
        // 지금 나를 보는 사람 → 언제부터. Dictionary: C로 치면 키로 찾는 해시 테이블
        readonly Dictionary<SightTarget, Look> watching = new();
        readonly Dictionary<SightTarget, Look> recent = new();   // 방금 끝난 시선
        readonly List<SightTarget> scratch = new();

        /// <summary>어떤 시선이 알아챌 만해졌다(곁눈이거나 noticeSeconds를 넘김). 시선 하나에 한 번, 내가 마주 보지 않을 때만. R-034d</summary>
        public event System.Action<SightTarget> Noticed;
        /// <summary>알아챈 시선이 끝났다: 누가, 몇 초 동안, 곁눈이었나. R-034d</summary>
        public event System.Action<SightTarget, float, bool> Ended;

        /// <summary>지금 나를 보고 있는 사람들 (내 눈에 보이는 사람만).</summary>
        public IEnumerable<SightTarget> Watchers
        {
            get { foreach (var pair in watching) if (IsNoticed(pair.Value, Time.time)) yield return pair.Key; }
        }

        // 곁눈(일부러 고른 흘끔)이거나 충분히 오래 봤을 때만 "알아챈 시선"이다
        bool IsNoticed(Look look, float until) => look.sidelong || until - look.start >= noticeSeconds;

        // =====================================================================
        // #3. 유니티 생명주기
        // =====================================================================

        void Awake()
        {
            eyes = GetComponent<Vision>();
            me = GetComponent<SightTarget>();
            if (me == null) Debug.LogError("GazeAwareness에는 SightTarget이 필요합니다.", this);
        }

        void Update()
        {
            if (me == null || Time.time < nextCheck) return;
            nextCheck = Time.time + checkInterval;

            foreach (var other in Vision.All)
            {
                if (other == eyes) continue;
                var body = other.GetComponent<SightTarget>();
                if (body == null) continue;
                bool looking = eyes.CanSee(body) && other.GazeTarget() == me;
                if (looking)
                {
                    if (!watching.TryGetValue(body, out var look))
                    {
                        watching[body] = look = new Look { start = Time.time };
                        recent.Remove(body);
                    }
                    look.sidelong |= other.Sidelong;
                    look.oneSided |= eyes.GazeTarget() != body;
                    if (!look.told && look.oneSided && IsNoticed(look, Time.time))
                    {
                        look.told = true;
                        Noticed?.Invoke(body);
                    }
                }
                else if (watching.TryGetValue(body, out var ended))
                {
                    ended.end = Time.time;
                    watching.Remove(body);
                    recent[body] = ended;
                    if (ended.told) Ended?.Invoke(body, ended.end - ended.start, ended.sidelong);
                }
            }

            // 오래된 "방금"과 사라진 사람을 지운다
            scratch.Clear();
            foreach (var pair in recent)
                if (pair.Key == null || Time.time - pair.Value.end > recentSeconds) scratch.Add(pair.Key);
            foreach (var key in scratch) recent.Remove(key);
            scratch.Clear();
            foreach (var key in watching.Keys) if (key == null) scratch.Add(key);
            foreach (var key in scratch) watching.Remove(key);
        }

        // =====================================================================
        // #4. 읽기
        // =====================================================================

        /// <summary>그 사람의 시선이 나에게 어땠는지 한 줄. 없으면 "". 사실만 적고 해석하지 않는다.</summary>
        public string Describe(SightTarget other)
        {
            if (other == null) return "";
            if (watching.TryGetValue(other, out var look) && IsNoticed(look, Time.time))
            {
                int seconds = Mathf.Max(1, Mathf.RoundToInt(Time.time - look.start));
                bool mutual = eyes.GazeTarget() == other;
                string how = mutual ? "눈이 마주친 채 " : look.sidelong ? "곁눈으로 " : "";
                return $"{how}나를 보고 있음, {seconds}초째";
            }
            if (recent.TryGetValue(other, out var past) && IsNoticed(past, past.end))
            {
                float length = past.end - past.start;
                if (past.sidelong && length < glanceSeconds) return "방금 나를 흘끔 봤음";
                // "N초 전"으로 잘못 읽히지 않게 "동안"을 붙인다
                return $"방금까지 나를 {Mathf.Max(0.2f, length):0.#}초 동안 봤음";
            }
            return "";
        }
    }
}
