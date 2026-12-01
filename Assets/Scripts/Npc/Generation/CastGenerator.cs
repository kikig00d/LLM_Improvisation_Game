using System;
using System.Collections.Generic;
using System.Text;
using Improv.Characters;
using Improv.Llm;
using Improv.Player;
using Improv.World;
using UnityEngine;

namespace Improv.Npc.Generation
{
    /// <summary>
    /// 판이 시작할 때 NPC 캐릭터 시트를 새로 만든다 (계획서 T-8, GDD 7장 Generating, IDEAS I-11).
    /// 1. 코드가 표(CharacterTables)에서 겹치지 않게 무작위로 고른다: 이름, 나이, 유년기·성년기 배경, 성격 특성, 믿는 것.
    /// 2. 사람들 사이에 겹치는 과거를 정한다: 모두 하나 이상, 그중 하나는 짙게(김전일식 갈등).
    /// 3. 겹치는 과거만 LLM이 쓴다: 진실 먼저, 그다음 각자의 판본 (PastWriter).
    /// 4. 시트로 묶어 각 NPC 두뇌에 끼운다. 그동안 시간은 멈추고 두뇌는 꺼 둔다.
    /// 같은 씨드면 1~2가 같다. 3의 글은 LLM 씨드로 최대한 같게 하지만 완전히 같다는 보장은 없다.
    /// "프리셋 쓰기"를 켜면 1~4를 건너뛰고 미리 써 둔 판(CastPreset)을 바로 끼운다. 시험할 때 로딩을 없애려고.
    /// 이 컴포넌트를 끄면 NPC는 씬에 연결된 손으로 쓴 시트를 그대로 쓴다.
    /// "플레이어 메이킹"을 켜면 먼저 플레이어가 메이킹 창에서 자기 캐릭터를 다 쓸 때까지 기다리고, NPC를 그 사람에 맞춰 만든다 (GDD R-029).
    /// 플레이어와 NPC 사이의 인연은 플레이어가 ⑧에서 정했을 때만 쓴다(R-035a). 프리셋 NPC와의 인연도 이때 새로 쓴다.
    /// "판 구성 창"을 켜면(R-035) 메이킹보다 먼저 판 구성 창이 뜨고, 채우기 NPC 수와 프리셋 NPC를 플레이어가 따로 고른다.
    /// 프리셋 NPC가 앞자리 몸에, 채우기 NPC가 그 뒤 몸에 들어가고 남는 몸은 산장에서 빠진다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class CastGenerator : MonoBehaviour
    {
        // =====================================================================
        // #1. 설정값
        // =====================================================================

        [SerializeField] CharacterTables tables;
        [SerializeField] LlmSettings llm;
        [SerializeField] List<NpcDialogueBrain> npcs = new();
        [Tooltip("켜면 생성하지 않고 이 프리셋을 그대로 쓴다 (로딩 없음). 끄면 매 판 새로 만든다")]
        [SerializeField] bool usePreset = true;
        [SerializeField] CastPreset preset;
        [Tooltip("0이면 매 판 새 씨드. 숫자를 넣으면 같은 사람들이 나온다 (Console에 쓴 씨드가 찍힌다)")]
        [SerializeField] int seed = 0;
        [Tooltip("과거를 쓸 때 LLM의 생각 단계. none이면 빠르지만 글이 엉성하고, low면 느리지만 공들인다")]
        [SerializeField] string reasoningEffort = "low";   // 시험: none은 약 20초지만 주어가 꼬이고 조건을 어겼다. low는 약 47초(2건)로 성격대로 갈린 판본을 썼다
        [SerializeField] int maxTokens = 3000;   // 생각을 켜면 생각 글자도 여기에 들어가서 넉넉해야 한다
        // 규격 줄(JSON 목록)로 바꾼 뒤 답이 길어져 대화용 기본값 60초를 넘겼다. 판 시작 때 한 번뿐이라 길게 준다.
        [SerializeField] int timeoutSeconds = 150;
        [Tooltip("켜면 판을 시작하기 전에 플레이어 캐릭터 메이킹 창을 띄우고, NPC를 그 사람에 맞춰 만든다 (R-029)")]
        [SerializeField] bool playerMaking = true;
        [SerializeField] PlayerPersona player;
        [SerializeField] MakingTemplates makingTemplates;
        [Header("판 구성 (R-035)")]
        [Tooltip("켜면 판을 시작할 때 판 구성 창을 띄워 채우기 NPC 수와 프리셋 NPC를 고른다. 끄면 위의 usePreset/preset대로 한다")]
        [SerializeField] bool castSetup = true;
        [Tooltip("판 구성 창에서 고를 수 있는 프리셋들. 들어 있는 시트가 모두 보기로 나온다")]
        [SerializeField] List<CastPreset> presetLibrary = new();

        // =====================================================================
        // #2. 상태
        // =====================================================================

        public static CastGenerator Instance { get; private set; }
        public bool IsGenerating { get; private set; }
        public string Status { get; private set; } = "";
        public int UsedSeed { get; private set; }
        public IReadOnlyList<CastMember> Cast => cast;
        public IReadOnlyList<SharedPast> Pasts => pasts;
        public IReadOnlyList<NpcCharacterSheet> Sheets => sheets;
        bool UsingPreset => usePreset && preset != null && preset.sheets.Count > 0;
        public bool Making => playerMaking && player != null && makingTemplates != null;
        /// <summary>메이킹 창이 떠 있어야 하는 동안 true. 창은 이것을 보고 연다.</summary>
        public bool WaitingForPlayer { get; private set; }
        public CharacterTables Tables => tables;
        public MakingTemplates Templates => makingTemplates;
        public LlmSettings Llm => llm;

        readonly List<CastMember> cast = new();
        readonly List<SharedPast> pasts = new();
        readonly List<NpcCharacterSheet> sheets = new();
        CastMember playerMember;   // 메이킹으로 만든 플레이어. cast(NPC 목록)에는 넣지 않는다

        // R-035: 이번 판의 구성. 프리셋 NPC가 npcs 앞자리, 채우기 NPC가 그 뒤다.
        readonly List<NpcCharacterSheet> runPresets = new();
        int fillerCount;
        int presetCount;           // 앞자리 몇 명이 프리셋인가 (몸을 고른 뒤 정해진다)
        bool setupDone;

        /// <summary>판 구성 창이 떠 있어야 하는 동안 true.</summary>
        public bool WaitingForSetup { get; private set; }
        /// <summary>고를 수 있는 NPC 수의 상한 = 씬에 있는 NPC 몸 수 (R-035 [가정]).</summary>
        public int BodyCount => npcs.Count;
        /// <summary>이번 판의 채우기 NPC 수 (판 구성을 마친 뒤).</summary>
        public int FillerCount => fillerCount;
        /// <summary>이번 판의 프리셋 NPC 이름들 (판 구성을 마친 뒤). 메이킹 ⑧의 '누구와' 보기.</summary>
        public List<string> PresetNames => runPresets.ConvertAll(s => s.displayName);
        /// <summary>판 구성 창을 처음 열 때의 값. 예전 설정(usePreset)과 같게 둔다.</summary>
        public int DefaultFillers => UsingPreset ? 0 : npcs.Count;
        public List<NpcCharacterSheet> DefaultPresets => UsingPreset ? preset.sheets.FindAll(s => s != null) : new List<NpcCharacterSheet>();

        /// <summary>판 구성 창의 프리셋 보기: 등록된 프리셋들의 시트 전부 (같은 시트는 한 번).</summary>
        public List<NpcCharacterSheet> PresetChoices()
        {
            var list = new List<NpcCharacterSheet>();
            foreach (var p in presetLibrary)
                if (p != null) foreach (var s in p.sheets) if (s != null && !list.Contains(s)) list.Add(s);
            return list;
        }

        /// <summary>판 구성 창의 "다음". 합이 몸 수를 넘으면 프리셋을 먼저 채우고 채우기 수를 줄인다.</summary>
        public void ConfirmSetup(int fillers, List<NpcCharacterSheet> chosen)
        {
            runPresets.Clear();
            foreach (var s in chosen) if (s != null && runPresets.Count < npcs.Count) runPresets.Add(s);
            fillerCount = Mathf.Clamp(fillers, 0, npcs.Count - runPresets.Count);
            setupDone = true;
        }

        // 과거 하나를 쓸 두 사람과 종류. (C의 작은 struct)
        struct Link
        {
            public int a, b;       // cast 번호. a가 -1이면 플레이어
            public bool heavy;
            public PastKind kind;
            public int yearsAgo;    // 몇 년 전 일인가. 어린 쪽이 그때 적어도 minAgeAtPast살이 되게 코드가 정한다
        }

        [Tooltip("겹치는 과거가 일어난 때, 두 사람 중 어린 쪽의 나이가 적어도 이만큼은 되게 한다")]
        [SerializeField] int minAgeAtPast = 10;

        // =====================================================================
        // #3. 유니티 생명주기
        // =====================================================================

        void Awake()
        {
            Instance = this;
            if (tables == null) { Debug.LogError("[CastGenerator] tables(CharacterTables)가 비어 있습니다.", this); enabled = false; return; }
            if (llm == null) { Debug.LogError("[CastGenerator] llm(LlmSettings)이 비어 있습니다.", this); enabled = false; return; }
            npcs.RemoveAll(n => n == null);
            if (playerMaking && player != null && makingTemplates == null)
                Debug.LogError("[CastGenerator] makingTemplates(MakingTemplates)가 비어 있어 플레이어 메이킹을 건너뜁니다.", this);
            if (castSetup)
            {
                // R-035: 판 구성 창이 고를 때까지 아무도 듣고 말하지 않는다.
                foreach (var npc in npcs) npc.enabled = false;
                WaitingForSetup = true;
                return;
            }
            ConfirmSetup(DefaultFillers, DefaultPresets);   // 창 없이: 예전 설정 그대로
            if (UsingPreset && !Making) return;   // 프리셋은 기다릴 것이 없어 두뇌를 끄지 않는다
            // 시트가 나오기 전에 NPC가 말을 듣고 답하지 않게 두뇌를 꺼 둔다.
            foreach (var npc in npcs) npc.enabled = false;
            if (Making) { WaitingForPlayer = true; return; }   // 메이킹 창이 떠 있는 동안은 "모이는 중" 덮개를 띄우지 않는다
            IsGenerating = true;
            Status = "산장에 사람들이 모이는 중...";
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // async Awaitable Start: 유니티가 Start를 기다릴 수 있는 비동기 함수로 부른다. LLM 답을 기다리는 동안 게임이 멈추지 않는다.
        async Awaitable Start()
        {
            if (!enabled) return;
            if (castSetup)
            {
                int pausedStep = PauseClock();   // 고르는 동안 시간은 멈춘다
                try { while (!setupDone) await Awaitable.NextFrameAsync(destroyCancellationToken); }
                catch (OperationCanceledException) { return; }
                ResumeClock(pausedStep);
                WaitingForSetup = false;
                if (Making) WaitingForPlayer = true;   // 이제 메이킹 창이 뜬다
            }
            TrimBodies();
            if (fillerCount == 0 && !Making)
            {
                // 프리셋만이고 메이킹도 없으면 LLM이 쓸 과거가 없다. 로딩 없이 바로 끼운다.
                ApplyPreset(PresetMembers(), new System.Random(seed != 0 ? seed : Environment.TickCount));
                foreach (var npc in npcs) npc.enabled = true;
                return;
            }
            int resumeStep = PauseClock();
            try
            {
                if (Making)
                {
                    // 플레이어가 메이킹 창에서 "시작"을 누를 때까지 기다린다. 한 프레임씩 쉬며 확인한다 (C의 폴링 루프와 같다).
                    while (!player.Ready) await Awaitable.NextFrameAsync(destroyCancellationToken);
                    WaitingForPlayer = false;
                    playerMember = player.Member;
                }
                IsGenerating = true;
                Status = "산장에 사람들이 모이는 중...";

                UsedSeed = seed != 0 ? seed : Math.Max(1, Environment.TickCount & 0x7fffffff);
                var rng = new System.Random(UsedSeed);   // 같은 씨드면 같은 순서로 같은 값이 나온다
                Debug.Log($"[캐스트] 씨드 {UsedSeed}. 같은 사람들을 다시 보려면 CastGenerator의 seed에 이 값을 넣는다.", this);

                // 프리셋 NPC(앞자리)는 손으로 쓴 판 그대로, 채우기 NPC(뒷자리)는 새로 만든다 (R-035).
                var presetCopies = PresetMembers();
                BuildMembers(rng);
                var links = new List<Link>();
                var playerLink = PickPlayerLink(rng);   // NPC끼리의 과거보다 먼저: 짝의 나이를 맞출 수 있게
                links.AddRange(PickLinks(rng));
                if (playerLink.HasValue) links.Add(playerLink.Value);

                var client = llm.CreateClient();
                for (int i = 0; i < links.Count; i++)
                {
                    Status = $"사람들의 과거를 쓰는 중... ({i + 1}/{links.Count})";
                    var options = new LlmRequestOptions { ReasoningEffort = reasoningEffort, MaxTokens = maxTokens, Seed = UsedSeed + i, TimeoutSeconds = timeoutSeconds };
                    var link = links[i];
                    pasts.Add(await PastWriter.WriteAsync(client, Member(link.a), Member(link.b), link.kind, link.heavy, link.yearsAgo, options, destroyCancellationToken));
                }

                for (int i = 0; i < presetCopies.Count; i++) AddPasts(presetCopies[i], cast[i], includePlayer: true);
                if (presetCopies.Count > 0) ApplyPreset(presetCopies, rng);
                for (int i = presetCount; i < cast.Count; i++)
                {
                    var m = cast[i];
                    var sheet = BuildSheet(m, includePlayer: true);
                    sheets.Add(sheet);
                    m.brain.ApplySheet(sheet);
                    ApplyAbilities(m.brain, m.abilities);
                }
                // 플레이어 몫의 판본은 플레이어만 안다. 관계도 창의 '나' 칸에서 읽는다.
                foreach (var p in pasts)
                    if (playerMember != null && p.a == playerMember) player.AddMemory(PastFormat.Memory(p.b.name, p.heavy, p.versionA));
                LogCast();
            }
            catch (OperationCanceledException) { }   // Play를 멈춰 취소됨
            finally
            {
                IsGenerating = false;
                Status = "";
                foreach (var npc in npcs) if (npc != null) npc.enabled = true;   // 유니티의 null 비교는 "파괴됨"도 잡는다
                ResumeClock(resumeStep);
            }
        }

        // =====================================================================
        // #4. 코드가 고르는 부분 (같은 씨드 → 같은 결과)
        // =====================================================================

        // 몸을 고른다 (R-035): 프리셋 NPC가 앞자리, 채우기 NPC가 그 뒤, 남는 몸은 산장에서 뺀다.
        void TrimBodies()
        {
            presetCount = Mathf.Min(runPresets.Count, npcs.Count);
            fillerCount = Mathf.Clamp(fillerCount, 0, npcs.Count - presetCount);
            int keep = presetCount + fillerCount;
            for (int i = keep; i < npcs.Count; i++) npcs[i].gameObject.SetActive(false);
            if (keep < npcs.Count) Debug.Log($"[캐스트] 이번 판은 프리셋 {presetCount}명 + 채우기 {fillerCount}명. 남는 몸 {npcs.Count - keep}개는 뺍니다.", this);
            npcs.RemoveRange(keep, npcs.Count - keep);
        }

        // 채우기 NPC (R-035): 플레이어 시트의 영향은 받지 않고, 이름·배경·하나뿐인 직업이 겹치지 않게만 한다.
        void BuildMembers(System.Random rng)
        {
            // 플레이어처럼 이 생성기가 만들지 않는 사람, 그리고 프리셋 NPC의 이름과는 겹치지 않게 한다.
            var usedNames = new HashSet<string>();
            foreach (var who in CharacterIdentity.All)
                if (!npcs.Exists(n => n.gameObject == who.gameObject)) usedNames.Add(who.DisplayName);
            foreach (var s in runPresets) usedNames.Add(s.displayName);
            var usedChildhoods = new HashSet<Background>();
            var usedAdulthoods = new HashSet<Background>();
            if (playerMember != null)
            {
                if (playerMember.childhood != null) usedChildhoods.Add(playerMember.childhood);
                if (playerMember.adulthood != null) usedAdulthoods.Add(playerMember.adulthood);
            }
            foreach (var s in runPresets) if (JobOf(s.publicProfile) is Background job) usedAdulthoods.Add(job);

            for (int i = presetCount; i < npcs.Count; i++)
            {
                var brain = npcs[i];
                var m = new CastMember { brain = brain };
                var identity = brain.GetComponent<CharacterIdentity>();
                m.id = identity != null ? identity.Id : -1;

                var entry = Pick(tables.names, rng, n => !usedNames.Contains(n.name));
                m.name = entry.name;
                m.female = entry.female;
                usedNames.Add(m.name);
                m.age = rng.Next(tables.ageRange.x, tables.ageRange.y + 1);

                // 배경은 한 판 안에서 되도록 겹치지 않게. unique(산장 관리인 등)는 절대 두 번 나오지 않는다.
                m.childhood = Pick(tables.childhoods, rng, c => !usedChildhoods.Contains(c));
                usedChildhoods.Add(m.childhood);
                m.adulthood = Pick(tables.adulthoods, rng, c => !usedAdulthoods.Contains(c), c => !(c.unique && usedAdulthoods.Contains(c)));
                usedAdulthoods.Add(m.adulthood);
                m.arrival = !string.IsNullOrWhiteSpace(m.adulthood.fixedArrival) ? m.adulthood.fixedArrival : Pick(tables.arrivalReasons, rng, _ => true);

                // 특성은 서로 부딪히지 않게 (수다쟁이 + 과묵함 X).
                foreach (var t in Shuffled(tables.traits, rng))
                {
                    if (m.traits.Count >= tables.traitsPerCharacter) break;
                    if (m.traits.Exists(have => have.conflicts.Contains(t.name) || t.conflicts.Contains(have.name))) continue;
                    m.traits.Add(t);
                }
                foreach (var belief in Shuffled(tables.beliefs, rng))
                {
                    if (m.beliefs.Count >= tables.beliefsPerCharacter) break;
                    m.beliefs.Add(belief);
                }
                // R-033a: 관습은 없는 사람이 더 흔하다. 있으면 하나만 (O-020 [가정]).
                if (tables.customs.Count > 0 && rng.NextDouble() < tables.customChance)
                    m.customs.Add(tables.customs[rng.Next(tables.customs.Count)]);

                // 평소 집중도(T-5)는 특성에서 나온다. 예민하고 의심 많으면 높고, 무심하면 낮다.
                float attention = 0.3f;
                foreach (var t in m.traits) attention += t.attention;
                m.attention = Mathf.Clamp(attention, 0.05f, 0.95f);
                m.abilities = RollAbilities(rng, m.childhood, m.adulthood);
                cast.Add(m);
            }
        }

        // 겹치는 과거: 모두 하나 이상, 그중 하나는 짙게 (사용자 결정 2026-11-25).
        // 순서를 섞어 앞의 두 사람이 짙은 과거를 갖고, 나머지는 앞사람 중 하나와 가벼운 인연을 갖는다.
        // R-035: 채우기 NPC끼리만 정한다. 프리셋 NPC는 손으로 쓴 과거를 이미 갖고 있다.
        List<Link> PickLinks(System.Random rng)
        {
            var links = new List<Link>();
            if (cast.Count - presetCount < 2) return links;
            var order = new List<int>();
            for (int i = presetCount; i < cast.Count; i++) order.Add(i);
            order = Shuffled(order, rng);

            int a0 = order[0], b0 = order[1];
            var heavy = Pick(tables.heavyPasts, rng, p => Fits(p, a0, b0));
            links.Add(new Link { a = a0, b = b0, heavy = true, kind = heavy, yearsAgo = YearsAgo(heavy, a0, b0, rng) });
            var usedLight = new HashSet<PastKind>();
            for (int k = 2; k < order.Count; k++)
            {
                int a = order[k], b = order[rng.Next(k)];
                // 나이가 안 맞는 종류(나이 차 큰 두 사람의 "동창" 등)는 고르지 않는다. 첫 시험에서 35세와 43세가 "고등학교 교실"에 있었다.
                var kind = Pick(tables.lightPasts, rng, p => !usedLight.Contains(p) && Fits(p, a, b), p => Fits(p, a, b));
                usedLight.Add(kind);
                links.Add(new Link { a = a, b = b, heavy = false, kind = kind, yearsAgo = YearsAgo(kind, a, b, rng) });
            }
            return links;
        }

        bool Fits(PastKind kind, int a, int b) => kind.maxAgeGap <= 0 || Mathf.Abs(Member(a).age - Member(b).age) <= kind.maxAgeGap;

        CastMember Member(int index) => index < 0 ? playerMember : cast[index];

        // 플레이어와 NPC 한 명의 가벼운 인연. 짙은 원한은 NPC끼리만.
        // R-035a: 플레이어가 ⑧에서 종류를 정했을 때만(직접 고름, 주사위, 모두 무작위). 비우면 인연이 없다.
        // 코드나 LLM이 멋대로 인연을 붙이지 않는다. '누구와'가 비면 이 판의 NPC 누구든, 정했으면 그 사람 안에서만.
        Link? PickPlayerLink(System.Random rng)
        {
            if (playerMember == null || cast.Count == 0 || string.IsNullOrWhiteSpace(playerMember.bond)) return null;   // Link?: 값이 없을 수도 있는 struct (C라면 포인터 + NULL)
            var kind = tables.lightPasts.Find(p => p.title == playerMember.bond);
            if (kind == null) { Debug.LogWarning($"[캐스트] 인연 '{playerMember.bond}'이(가) 표에 없어 쓰지 않습니다.", this); return null; }
            string with = playerMember.bondWith ?? "";
            var who = new List<int>();
            for (int i = 0; i < cast.Count; i++)
                if (with == "" || (with == PersonaDraft.AnyFiller ? i >= presetCount : cast[i].name == with)) who.Add(i);
            if (who.Count == 0) { Debug.LogWarning($"[캐스트] 인연의 상대 '{with}'이(가) 이 판에 없어 쓰지 않습니다.", this); return null; }
            var fitting = who.FindAll(i => Fits(kind, -1, i));
            int b = fitting.Count > 0 ? fitting[rng.Next(fitting.Count)] : who[rng.Next(who.Count)];
            if (fitting.Count == 0)
            {
                // 동창처럼 나이가 맞아야 하는 인연인데 맞는 NPC가 없다. 채우기 NPC면 나이를 플레이어에 맞춘다.
                if (b >= presetCount)
                {
                    int gap = kind.maxAgeGap;
                    cast[b].age = Mathf.Clamp(playerMember.age + rng.Next(-gap, gap + 1), tables.ageRange.x, tables.ageRange.y);
                }
                else Debug.LogWarning($"[캐스트] '{kind.title}'에 나이가 맞는 프리셋 NPC가 없어 {cast[b].name}과(와) 그대로 씁니다.", this);
            }
            return new Link { a = -1, b = b, heavy = false, kind = kind, yearsAgo = YearsAgo(kind, -1, b, rng) };
        }

        // 프리셋 시트를 복사해 재료로 바꾼다. 원본 에셋에 플레이어와의 과거를 적으면 에셋 파일이 바뀌어 버리므로 사본에 적는다.
        List<NpcCharacterSheet> PresetMembers()
        {
            var copies = new List<NpcCharacterSheet>();
            for (int i = 0; i < presetCount; i++)
            {
                var copy = Instantiate(runPresets[i]);
                copy.name = runPresets[i].name;
                copies.Add(copy);
                var identity = npcs[i].GetComponent<CharacterIdentity>();
                // 손으로 쓴 소개("54세 남자. 직업은 산장 관리인. …")에서 나이와 성별만 읽는다. 나머지는 글 그대로 LLM에 준다.
                var m = new CastMember { brain = npcs[i], id = identity != null ? identity.Id : -1, name = copy.displayName, profileOverride = copy.publicProfile };
                var age = System.Text.RegularExpressions.Regex.Match(copy.publicProfile ?? "", @"(\d+)세");
                m.age = age.Success ? int.Parse(age.Groups[1].Value) : 40;
                m.female = (copy.publicProfile ?? "").Contains("여자");
                cast.Add(m);
            }
            return copies;
        }

        /// <summary>프리셋 NPC가 이미 맡은 이름과 직업. 메이킹 창의 보기에서 뺀다 (생성할 때는 NPC가 플레이어를 피하므로 빈다).</summary>
        public void Taken(ICollection<string> names, ICollection<string> jobs)
        {
            foreach (var s in runPresets)
            {
                names.Add(s.displayName);
                foreach (var a in tables.adulthoods) if ((s.publicProfile ?? "").Contains($"직업은 {a.title}")) jobs.Add(a.title);
            }
        }

        // 언제 일어났나. LLM이 나이 계산을 자주 틀려서 코드가 정한다.
        // 보통: 1년 전부터 어린 쪽이 minAgeAtPast살이던 때까지. youth: 둘 다 10~18살이던 때.
        int YearsAgo(PastKind kind, int a, int b, System.Random rng)
        {
            int younger = Mathf.Min(Member(a).age, Member(b).age), older = Mathf.Max(Member(a).age, Member(b).age);
            if (kind.youth)
            {
                int from = Mathf.Max(1, older - 18), to = younger - 10;   // 이 범위면 둘 다 10~18살
                if (from <= to) return rng.Next(from, to + 1);
            }
            return rng.Next(1, Mathf.Max(2, younger - minAgeAtPast + 1));
        }

        // =====================================================================
        // #5. 시트로 묶기
        // =====================================================================

        NpcCharacterSheet BuildSheet(CastMember m, bool includePlayer)
        {
            var sheet = ScriptableObject.CreateInstance<NpcCharacterSheet>();
            sheet.name = $"Generated_{m.name}";
            sheet.displayName = m.name;

            var traitText = new List<string>();
            foreach (var t in m.traits) traitText.Add($"{t.name}({t.description})");
            sheet.publicProfile = $"{m.age}세 {(m.female ? "여자" : "남자")}. 직업은 {m.adulthood.title}. {m.adulthood.story} " +
                                  $"어린 시절은 {m.childhood.title}. {m.childhood.story} 산장에 온 까닭: {m.arrival} 성격: {string.Join(", ", traitText)}.";

            // 말투: 왈도체의 기본(짧고 투박) 위에 배경의 말투 힌트를 얹는다.
            var speech = new StringBuilder("아주 짧고 투박한 문장. 쉬운 단어만 쓴다. 한 번에 1~2문장.");
            foreach (var bg in new[] { m.childhood, m.adulthood })
                if (!string.IsNullOrWhiteSpace(bg.speechHint)) speech.Append(' ').Append(bg.speechHint);
            sheet.speechStyle = speech.ToString();

            sheet.baselineAttention = m.attention;
            if (m.abilities != null) sheet.abilities = m.abilities.Clone();
            sheet.beliefs.AddRange(m.beliefs);
            sheet.customs.AddRange(m.customs);
            AddPasts(sheet, m, includePlayer);
            return sheet;
        }

        // 겹치는 과거 중 이 사람의 판본을 시트에 적는다.
        // includePlayer가 false면 플레이어와의 과거는 뺀다 (프리셋으로 저장할 때: 다음 판의 플레이어는 다른 사람이다).
        void AddPasts(NpcCharacterSheet sheet, CastMember m, bool includePlayer)
        {
            foreach (var past in pasts)
            {
                var mine = past.VersionOf(m);
                if (mine == null) continue;
                if (!includePlayer && (past.a.isPlayer || past.b.isPlayer)) continue;
                // 규격 줄로 찍는다 (PastFormat). 긴 서술보다 주어와 사실이 덜 흔들린다 (사용자 결정 2026-11-25).
                sheet.pasts.Add(PastFormat.Memory(past.Other(m).name, past.heavy, mine));
                // 묵은 감정 (I-12). LLM이 숫자를 안 줬으면 짙음에 따라 코드가 채운다 [가정].
                int affinity = mine.affinity >= 0 ? Mathf.Clamp(mine.affinity, 0, 100) : past.heavy ? 25 : 60;
                sheet.oldFeelings.Add(new OldFeeling { name = past.Other(m).name, value = affinity, why = mine.feeling });
            }
        }

        // 미리 써 둔 판을 끼운다. 두뇌의 Start(첫 생각)보다 먼저 돈다 (DefaultExecutionOrder -50).
        void ApplyPreset(List<NpcCharacterSheet> source, System.Random rng)
        {
            int count = Mathf.Min(npcs.Count, source.Count);
            var sb = new StringBuilder();
            sb.AppendLine($"[캐스트] 프리셋 NPC {count}명을 씁니다 (생성 안 함)");
            for (int i = 0; i < count; i++)
            {
                var sheet = source[i];
                if (sheet == null) continue;
                sheets.Add(sheet);
                npcs[i].ApplySheet(sheet);
                // 능력치를 안 적은 옛 프리셋은 소개 글의 직업으로 굴린다. 원본 에셋에 적지 않고 몸에만 넣는다.
                var scores = sheet.abilities != null && sheet.abilities.set ? sheet.abilities : RollAbilities(rng, null, JobOf(sheet.publicProfile));
                ApplyAbilities(npcs[i], scores);
                sb.AppendLine($"- {npcs[i].name} ← {sheet.displayName}: {sheet.publicProfile}");
            }
            // 고른 시트가 든 프리셋의 진실만 찍는다 (월드 데이터, LLM에는 안 감).
            var libraries = new List<CastPreset>(presetLibrary);
            if (preset != null) libraries.Add(preset);
            var printed = new HashSet<CastPreset>();
            foreach (var lib in libraries)
                if (lib != null && printed.Add(lib) && runPresets.Exists(s => lib.sheets.Contains(s)))
                    foreach (string truth in lib.truths) sb.AppendLine($"* 진실: {truth}");
            Debug.Log(sb.ToString(), this);
        }

        // =====================================================================
        // #5-1. 능력치 (R-031b)
        // =====================================================================

        AbilityScores RollAbilities(System.Random rng, Background childhood, Background adulthood)
        {
            if (tables.abilityRules == null) return null;
            var bonuses = new List<AbilityBonus>();
            if (childhood != null) bonuses.AddRange(childhood.abilityBonus);
            if (adulthood != null) bonuses.AddRange(adulthood.abilityBonus);
            return tables.abilityRules.Roll(rng, bonuses, adulthood != null ? adulthood.skills : null);
        }

        Background JobOf(string profile) => tables.adulthoods.Find(a => (profile ?? "").Contains($"직업은 {a.title}"));

        static void ApplyAbilities(NpcDialogueBrain brain, AbilityScores scores)
        {
            var body = brain.GetComponent<CharacterAbilities>();
            if (body != null && scores != null) body.Apply(scores);
        }

        void LogCast()
        {
            var sb = new StringBuilder($"[캐스트] 씨드 {UsedSeed}로 만든 사람들\n");
            if (playerMember != null)
                sb.AppendLine($"- 플레이어 {playerMember.name}: {string.Join(" ", PersonaDraft.Sentences(playerMember))} 지난 일 {playerMember.personal.Count}줄");
            foreach (var m in cast)
            {
                if (m.adulthood == null) continue;   // 프리셋 NPC는 위의 프리셋 로그에 이미 찍었다
                var traits = new List<string>();
                foreach (var t in m.traits) traits.Add(t.name);
                sb.AppendLine($"- {m.name}(id {m.id}) {m.age}세 {(m.female ? "여" : "남")}, {m.childhood.title} → {m.adulthood.title}, 성격 {string.Join("·", traits)}, 집중도 {m.attention:0.00}, 믿음: {string.Join(" / ", m.beliefs)}");
                var body = m.brain != null ? m.brain.GetComponent<CharacterAbilities>() : null;
                if (body != null) sb.AppendLine("  " + body.Describe().Replace("\n", " / "));
            }
            foreach (var p in pasts)
            {
                sb.AppendLine($"* {p.a.name} - {p.b.name}: {p.kind}{(p.heavy ? " (짙음)" : "")}{(p.fromLlm ? "" : " [대체 글]")}");
                sb.AppendLine($"  진실: {PastFormat.Truth(p)}");
                sb.AppendLine($"  {p.a.name}의 기억: {PastFormat.Memory(p.b.name, p.heavy, p.versionA)} (묵은 감정 {p.versionA.affinity})");
                sb.AppendLine($"  {p.b.name}의 기억: {PastFormat.Memory(p.a.name, p.heavy, p.versionB)} (묵은 감정 {p.versionB.affinity})");
            }
            Debug.Log(sb.ToString(), this);
        }

        // =====================================================================
        // #6. 도우미
        // =====================================================================

        // 조건에 맞는 것 중 무작위 하나. 맞는 것이 없으면 둘째 조건(필수 조건)만 보고, 그래도 없으면 아무거나.
        static T Pick<T>(List<T> list, System.Random rng, Func<T, bool> prefer, Func<T, bool> require = null)
        {
            var candidates = list.FindAll(x => prefer(x) && (require == null || require(x)));
            if (candidates.Count == 0 && require != null) candidates = list.FindAll(x => require(x));
            if (candidates.Count == 0) candidates = list;
            return candidates[rng.Next(candidates.Count)];
        }

        // 피셔-예이츠 섞기. 원본은 그대로 두고 섞인 사본을 돌려준다.
        static List<T> Shuffled<T>(List<T> list, System.Random rng)
        {
            var copy = new List<T>(list);
            for (int i = copy.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (copy[i], copy[j]) = (copy[j], copy[i]);
            }
            return copy;
        }

        // 만드는 동안 시간을 멈춘다 (GDD 7장 Generating). 원래 속도 단계를 돌려준다.
        static int PauseClock()
        {
            var clock = GameClock.Instance;
            if (clock == null) return -1;
            int step = clock.Step;
            clock.SetStep(0);
            return step;
        }

        static void ResumeClock(int step)
        {
            var clock = GameClock.Instance;
            if (clock != null && step > 0) clock.SetStep(step);
        }

#if UNITY_EDITOR
        // Play 중 Inspector의 ⋮ 메뉴에서 고른다. 마음에 드는 판을 프리셋으로 남겨 두고, preset 칸에 넣어 다시 쓸 수 있다.
        [ContextMenu("만든 판을 프리셋으로 저장")]
        void SavePreset()
        {
            if (presetCount > 0) { Debug.LogWarning("[캐스트] 프리셋 NPC가 섞인 판은 다시 저장하지 않습니다.", this); return; }
            if (sheets.Count == 0 || pasts.Count == 0) { Debug.LogWarning("[캐스트] 아직 만든 판이 없습니다. 프리셋을 끄고 Play한 뒤, 생성이 끝나면 고르세요.", this); return; }
            const string parent = "Assets/Data/Characters";
            string folder = $"{parent}/Cast_{UsedSeed}";
            if (!UnityEditor.AssetDatabase.IsValidFolder(folder)) UnityEditor.AssetDatabase.CreateFolder(parent, $"Cast_{UsedSeed}");
            var saved = ScriptableObject.CreateInstance<CastPreset>();
            // 플레이어와의 과거는 빼고 다시 묶는다. 다음 판의 플레이어는 다른 사람일 수 있다.
            foreach (var m in cast)
            {
                var copy = BuildSheet(m, includePlayer: false);
                UnityEditor.AssetDatabase.CreateAsset(copy, $"{folder}/{m.name}.asset");
                saved.sheets.Add(copy);
            }
            foreach (var p in pasts) if (!p.a.isPlayer && !p.b.isPlayer) saved.truths.Add(PastFormat.Truth(p));
            UnityEditor.AssetDatabase.CreateAsset(saved, $"{folder}/CastPreset_{UsedSeed}.asset");
            UnityEditor.AssetDatabase.SaveAssets();
            Debug.Log($"[캐스트] 이 판을 {folder}에 프리셋으로 저장했습니다. CastGenerator의 preset 칸에 넣으면 다시 쓸 수 있습니다.", this);
        }
#endif
    }
}
