# M19a 페르소나: 떠오름과 다툼 — 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**상태:** 구현 전, 사용자 검토 대기 (2026-12-07). 게임 방향을 바꿀 수 있어 멈춰 둠.

**Goal:** 손으로 쓴 경찰 한 명이 들은 말에서 옛 기억을 떠올리고, 두 페르소나가 다툰 뒤 타협한 감정대로 말하고 움직이는지 본다.

**Architecture:** 계산은 순수 C# 클래스 `PersonaRecall`이 맡는다(유니티 없이 예시 숫자로 시험). `NpcDialogueBrain`은 말을 들은 차례에만 검색하고, 떠오른 것이 있으면 그 차례의 LLM 요청에만 글 한 덩이와 JSON 두 칸(`voices`, `settle`)을 더한다. LLM 호출 수는 그대로다(P-4).

**Tech Stack:** Unity 6000.3.14f1, C#, `JsonUtility`, 기존 LLM 연결. 새 패키지 없음.

**Spec:** [2026-12-03-m19-persona-design.md](../specs/2026-12-03-m19-persona-design.md)의 M19a 부분. M19b(주석 늘리기, 잠 압축, 관계 합치기)는 만들지 않는다.

## Global Constraints

- 퍼지는 양 = 지금 양 × 0.5 × 세기 ÷ max(5, 그 항목의 세기 합). 6걸음까지. 세기는 1~5.
- 떠오름 = 가까움 × 영향력 × 자극. 0.4 이상이면 떠오른다. 기억은 한 번에 3개까지. 데자뷔는 가까움 0.7 이상.
- 영향력 = 그 페르소나의 세기 합 ÷ 가장 강한 페르소나의 세기 합. 페르소나가 없는 기억은 0.5.
- 자극 = 1 + 최근 60초(게임 시간)에 생긴 가장 큰 호감 변화의 크기 ÷ 50.
- 태그 사전의 내용과 페르소나의 태그는 LLM에 넘기지 않는다. 태그는 단어 사전의 단어나 `@시기 이름`만 쓴다.
- 누가 이길지, 다툴지 말지는 코드가 정하지 않는다(R-016b).
- 새 칸이 빈 NPC는 프롬프트와 스키마가 지금과 글자 하나 다르지 않아야 한다(새 단어 20개가 목록에 느는 것만 예외).
- 주석은 한국어로 왜 + GDD ID. 튜닝 값은 `[SerializeField]`. 에셋은 열린 에디터에서 C#(`unity command script eval --file`)으로 바꾼다.
- 작업은 `feature/m19-persona`에서. 푸시와 합치기는 사용자가 말할 때만. `Assets/_Recovery`는 커밋하지 않는다.

## 설계 문서가 비워 둔 곳에서 내가 정한 것

- **검색어는 들은 문장의 단어 전부**다(조사, 부호만 뺀다). 열쇠말이 하나도 없으면 검색하지 않는다. 열쇠말만 넣으면 "누구 열쇠 훔치다"에도 과자 기억이 떠올라 너무 쉽다.
- **한꺼번에 여러 말을 들었으면** 말마다 따로 재고, 가장 세게 떠오른 말 하나의 결과만 쓴다. 섞으면 잡담이 검색을 흐린다.
- **떠오른 기억은 그 차례의 요청에만** 붙이고 대화 맥락에는 남기지 않는다. 남기면 다음 말에도 같은 기억이 따라온다.
- **태그 사전은 글 한 줄씩** 적는다(`결핍: 가족 3, 아이 2, @유년기 아들 3`). 단어 사전과 같은 모양이라 Inspector에서 읽고 고치기 쉽다.
- **페르소나가 둘보다 적은 NPC**는 기억만 떠오르고 다툼은 열리지 않는다.
- 검색은 단어 사전이 있어야 하므로 `grammarBound`를 끈 NPC는 떠올리지 않는다.

## Review Focus

1. `says` 안에 `]`나 `\"`가 들어 있어도 다툰 말이 대화 맥락에 남지 않는다 → Task 3.
2. LLM이 같은 페르소나를 두 번 쓰거나 하나만 쓰면 다툼만 버리고 말과 행동은 그대로 한다 → Task 3.
3. 시트의 오타(사전에 없는 단어, 없는 페르소나, 세기 9, 콜론 없는 줄)는 경고하고 그 조각만 건너뛴다. 게임은 멈추지 않는다 → Task 1.
4. 잡담과 열쇠말이 한꺼번에 들려도 열쇠말 쪽이 떠오른다 → Task 2.
5. 판 구성으로 시트가 바뀌면 앞 시트의 기억이 남지 않는다 → Task 2.

## 파일

| 파일 | 하는 일 |
|---|---|
| `Assets/Scripts/Npc/PersonaRecall.cs` (새로) | 태그 사전 읽기, 퍼지기, 가까움, 떠오름, 자체 점검 |
| `Assets/Scripts/Npc/NpcCharacterSheet.cs` | 페르소나 표, 태그 사전, 사건 칸 |
| `Assets/Scripts/Npc/NpcPrompt.cs` | 페르소나 표 글, 떠오른 것과 다툼 안내 글 |
| `Assets/Scripts/Npc/NpcDialogueBrain.cs` | 검색 부르기, 자극, 스키마 칸, 다툼 읽기 |
| `Assets/Scripts/UI/RelationChartWindow.cs` | 개발자 보기의 마지막 다툼 |
| `Assets/Data/Dialogue/Words.txt` | 새 단어 20개 |
| `Assets/Data/Characters/TestCast/Police/` (새로) | 경찰 시트와 프리셋 |

시험용 eval 파일은 스크래치패드에 두고 커밋하지 않는다. 아래에서 `<S>`는 그 폴더다. 실행 명령은 모두 이 모양이다.

```powershell
unity command script eval --caller plugin --skill unity-cli --file "<S>/파일.cs" --project-path .
```

---

### Task 1: 떠오름 계산 (PersonaRecall)과 시트의 새 칸

**Files:** Create `Assets/Scripts/Npc/PersonaRecall.cs`; Modify `Assets/Scripts/Npc/NpcCharacterSheet.cs`

**Produces** (namespace `Improv.Npc`)

```csharp
// NpcCharacterSheet에 더할 칸. OldFeeling처럼 같은 파일의 [Serializable] 클래스로 둔다.
public List<Persona> personas = new();
public List<string> tagNotes = new();      // "결핍: 가족 3, 아이 2, @유년기 아들 3"
public List<LifeEvent> lifeEvents = new();

public class Persona   { public string period, field, name, tags; [Range(-50,50)] public int feeling;
                         public string Key => $"{period} {name}"; }   // tags: "가족 3, 결핍 3, 아이 2"
public class LifeEvent { public string what, when, persona, felt, tags; }   // persona: "유년기 아들" 또는 빈칸, tags: "가족, 배고프다"

public sealed class PersonaRecall
{
    public class Memory { public LifeEvent Event; public Persona Persona; public float Nearness, Score; public bool DejaVu; }
    public class Result { public List<Memory> Memories; public List<Persona> Personas; public string Log;
                          public float Top; public bool Any => Memories.Count + Personas.Count > 0; }

    public PersonaRecall(NpcCharacterSheet sheet, Func<string, bool> isWord, Action<string> warn);
    public Result Search(IReadOnlyList<string> words, float recentFeeling);   // 검색하지 않으면 null
    public float SpreadTotal(string word);                                    // 자체 점검용
    public static bool SelfCheck(out string report);
}
```

- `Personas`는 스스로 떠오른 것과 떠오른 기억이 속한 것을 겹치지 않게 합친 것이다.
- `Top`은 걸러지기 전의 가장 큰 떠오름이다. `Log`는 모든 기억과 페르소나의 `가까움 × 영향력 × 자극 = 떠오름`을 큰 순서로 적고 떠오른 것 앞에 ★를 붙인다.
- 페르소나의 태그는 `@시기 이름` 항목의 주석으로 사전에 넣는다.

- [ ] **Step 1: 시험 파일 쓰기.** `<S>/m19_check.cs`: `string r; bool ok = Improv.Npc.PersonaRecall.SelfCheck(out r); return ok + "\n" + r;`
- [ ] **Step 2: 실행해 실패 보기.** 기대: `PersonaRecall`이 없다는 컴파일 오류(CS0234).
- [ ] **Step 3: 시트 칸과 `PersonaRecall` 구현.** `SelfCheck`는 아래 세 사전을 `ScriptableObject.CreateInstance`로 만들고(끝나면 `DestroyImmediate`) 표를 확인한다. 오차는 0.01이다.

```
경찰   결핍: 가족 3, 아이 2, @유년기 아들 3 / 가족: 결핍 3, 무섭다 2 / 아이: 결핍 2, 배고프다 1 / 배고프다: 결핍 3, 아이 2
       훔치다: 범인 3, 배고프다 1, @장년기 경찰 3 / 범인: 훔치다 3, @장년기 경찰 2 / 경찰: 거짓말 3, @장년기 경찰 2 / 거짓말: 경찰 3, 돈 2
       유년기 아들(가족 3, 결핍 3, 아이 2)  장년기 경찰(훔치다 3, 범인 3, 거짓말 2)
       기억: 과자를 집었다가 쫓겨났다(유년기 아들; 가족, 배고프다, 훔치다, 결핍) / 동료가 뒷돈을 받았다(장년기 경찰; 경찰, 돈, 거짓말)
노인   높다: 떨어지다 3, 무섭다 3 / 떨어지다: 높다 3, 무섭다 3 / 무섭다: 높다 2
       소년기 아들(떨어지다 2, 무섭다 1)  노년기 할아버지(가족 5, 피곤하다 3)
       기억: 나무에서 떨어졌다(소년기 아들; 높다, 떨어지다, 무섭다)
의사   아프다: @장년기 의사 3, 죽다 2 / 죽다: @장년기 의사 3, 아프다 2 / 아이: 아프다 2 / 울다: 아프다 1
       장년기 의사(아프다 5, 죽다 4, 지키다 3)  유년기 아들(울다 1, 가족 1)
       기억: 떼쓰다가 혼자 남겨졌다(유년기 아들; 울다, 아이, 가족)
```

| 사전 | 검색어 | 최근 감정 | 기대 |
|---|---|---|---|
| 경찰 | 배고프다 사과 훔치다 | 0 | 첫 기억 = 과자, 가까움 0.65, 떠오름 0.65, `Personas`에 유년기 아들 |
| 경찰 | 안녕 | 0 | `null` |
| 노인 | 높다 떨어지다 | 0 | 떠오름 0.35, `Memories` 비어 있음 |
| 노인 | 높다 떨어지다 | 40 | 떠오름 0.64, 데자뷔 참 |
| 의사 | 아이 울다 | 0 | 떠오름 0.14, `Memories` 비어 있음 |
| 여덟 단어가 서로 세기 5 | `SpreadTotal` | | 2 이하 |
| 빈 시트 | 훔치다 | 0 | `null`, 경고 0개 |
| 오타 시트: `결핍 가족 3`(콜론 없음), `돈: 없는말 3, 약속 9`, 기억의 persona `청년기 유령` | 돈 | 0 | 예외 없음, 경고 4개, 약속의 세기는 5, 유령의 기억은 영향력 0.5 |

- [ ] **Step 4: 다시 실행.** `unity recompile` 뒤 Step 1 파일. 기대: 첫 줄 `True`.
- [ ] **Step 5: 커밋.** `M19a: PersonaRecall and persona fields on the sheet`

### Task 2: 말을 들었을 때 떠올리기 (두뇌와 프롬프트)

**Files:** Modify `Assets/Scripts/Npc/NpcDialogueBrain.cs`, `Assets/Scripts/Npc/NpcPrompt.cs`

**Consumes:** Task 1의 `PersonaRecall`, `Persona`, `LifeEvent`.

**Produces**
- `NpcDialogueBrain`: `[SerializeField] bool recallOn = true` (Tooltip: 끄면 검색과 다툼만 없고 페르소나 표는 그대로), `PersonaRecall.Result Recall(IReadOnlyList<string> heardTexts)`, `float RecentFeeling()`.
- `NpcPrompt.DescribePersonas(NpcCharacterSheet sheet)` → 표가 비면 `""`.
- `NpcPrompt.DescribeRecall(PersonaRecall.Result evoked, bool conflict)` → 떠오른 것 글. 다툼 안내는 Task 3이 채운다.

정해진 글:

```
네 안의 여러 나 (모두 한 사람인 너의 여러 시절과 자리다. 숫자는 그때의 나를 좋아하는 정도, -50~50):
- 유년기 아들 (가족): +10
- 장년기 경찰 (직업): -10
평소에는 하나로 움직인다.
```

```
[떠오른 것] 방금 들은 말에 네 머릿속에 떠올랐다. 남에게는 안 들린다.
떠오른 기억 (유년기, 아들로서): 과자를 집었다가 쫓겨났다. 서러웠다.
떠오른 기억 (소년기, 학생으로서): 학교 지붕에서 떨어져 죽을 뻔했다. 무서웠다. 전에도 이런 일이 있었던 것 같다.
떠오른 나: 유년기 아들, 장년기 경찰
```

"로서/으로서"는 `Improv.UI.Josa.Fit(이름, "으로")` 뒤에 "서"를 붙인다. 페르소나가 없는 기억은 `떠오른 기억 (유년기):`로 쓴다.

- [ ] **Step 1: 시험 파일 쓰기.** `<S>/m19_prompt.cs`: 임시 시트로 위 두 글이 그대로 나오는지, 빈 시트의 `DescribePersonas`가 `""`인지 비교한다. 실행해 실패(CS0117)를 본다.
- [ ] **Step 2: 프롬프트 글 구현.** 표는 `BuildSystem`의 관계 글 바로 뒤에 둔다. 빈 시트면 한 줄도 더하지 않는다. Step 1 통과.
- [ ] **Step 3: 두뇌에 잇기.**
  - `PersonaRecall`은 `Awake`에서 사전을 읽은 뒤와 `ApplySheet`에서 새로 만든다. 사전이 없거나 시트의 사건과 페르소나가 모두 비면 null이다. 경고는 `Debug.LogWarning(..., this)`.
  - `ReplyLoopAsync`에서 `pending`을 비우기 전에 들은 글을 모아 둔다. 안전장치(`maxNpcChain`)를 지난 뒤 `heardSpeech`일 때만 `Recall`을 부른다. 혼자 생각하는 차례에는 부르지 않는다. 이것으로 "한 자극에 한 번"이 지켜진다.
  - `Recall`은 말마다 `grammar.SplitSentence`에서 조사와 부호를 빼고 겹치지 않게 해 `Search`하고, `Top`이 가장 큰 결과를 돌려준다. `[NPC 이름] 떠오름:` 로그에 `Log`를 적는다.
  - 떠오른 것이 있으면 `messages` 맨 끝에 `ChatMessage.User(DescribeRecall(...))`을 더한다. `shortTerm`에는 넣지 않는다.
  - `ApplyRelation`에서 호감이 실제로 적혔을 때(`mod != null`, 애정 아님) `(Time.time, |change.value|를 100으로 자른 값)`을 목록에 남긴다. `RecentFeeling()`은 60초가 지난 것을 지우고 가장 큰 값을 준다. `FeelingMod.fadeStart`는 상쇄 때 바뀌므로 쓰지 않는다.
- [ ] **Step 4: Play에서 확인.** 리플렉션으로 NPC 한 명에게 Task 1의 경찰 사전을 담은 임시 시트를 `ApplySheet`하고 `Recall`을 직접 부른다.
  - `["안녕", "춥다"]` → null.
  - `["안녕 오늘 춥다", "배고프다 사과 훔치다"]` → 첫 기억이 과자, 떠오름 0.65.
  - 빈 시트로 다시 `ApplySheet`한 뒤 같은 말 → null.
  - `recallOn`을 끄고 경찰 시트 → null, 시스템 프롬프트에는 `네 안의 여러 나`가 있다.
- [ ] **Step 5: 커밋.** `M19a: heard words evoke memories in the NPC brain`

### Task 3: 다툼 (스키마, 안내 글, 읽기, 개발자 보기)

**Files:** Modify `NpcDialogueBrain.cs`, `NpcPrompt.cs`, `Assets/Scripts/UI/RelationChartWindow.cs:403`

**Consumes:** Task 2의 `Recall`, `DescribeRecall(evoked, conflict)`.

**Produces**
- `static string NpcDialogueBrain.WithConflict(string schema, List<string> personaKeys)`: `properties`와 `required`의 맨 앞에 `voices`, `settle`을 끼운다. `voices`는 0~2칸, 칸은 `{persona: enum, says: string}`이고 둘 다 required다.
- `static string NpcDialogueBrain.ForHistory(string replyJson)`: `options`, `pick`, `voices`를 지운 글. `settle`은 남긴다.
- `NpcDecision.voices`(`Voice[] {persona, says}`), `NpcDecision.settle`.
- `static string NpcDialogueBrain.ConflictText(...)`: 다툼이 맞으면 아래 세 줄, 아니면 `""`.
- `public string LastConflict { get; private set; } = ""`.
- `[SerializeField] int conflictExtraTokens = 120`: 다툼이 열린 차례에만 답 길이에 더한다(잘린 JSON 방지).

다툼 안내 글. `DescribeRecall(evoked, conflict: true)`일 때만 떠오른 것 뒤에 붙는다.

```
이번 답은 JSON 맨 앞에 voices와 settle을 먼저 적는다. 네 안의 여러 나 가운데 이 일을 서로 다르게 느끼는 둘이 있으면 voices에 한마디씩 적는다. 떠오르지 않은 나를 골라도 된다.
settle에는 둘이 다툰 끝에 네가 품은 감정을 한 줄로 적는다. 더 좋아하는 나에게 기울기 쉽지만, 요즘 네 기분과 떠오른 기억도 함께 본다. 그 뒤의 options, 말, 행동은 settle에 맞춘다.
  보기: 의사가 아픈 도둑을 봤다 → "voices": [{"persona": "장년기 의사", "says": "아픈 사람이다. 봐 줘야 한다"}, {"persona": "청년기 가게 주인", "says": "나도 도둑맞아 망했다"}], "settle": "밉지만 약은 주자"
다르게 느끼지 않으면 voices는 [], settle은 ""로 둔다.
```

보기는 경찰이 아닌 사람으로 쓴다. 경찰 보기를 주면 시험에서 그대로 베낀 것인지 알 수 없다.

- [ ] **Step 1: 시험 파일 쓰기.** `<S>/m19_conflict.cs`(비공개 멤버는 리플렉션). 실행해 실패를 본다.
  - `WithConflict`를 거친 실제 스키마를 파일로 써서 Python `json`으로 읽어 첫 칸이 `voices`, 둘째가 `settle`, `required`도 같은 순서.
  - `ForHistory("{\"voices\":[{\"persona\":\"장년기 경찰\",\"says\":\"[도둑]이다 \\\"잡아\\\"\"}],\"settle\":\"넘어가자\",\"options\":[\"가\",\"나\"],\"pick\":1,\"look_at\":\"\"}")` → `{"settle":"넘어가자","look_at":""}`.
  - `ConflictText`: 경찰 + 유년기 아들 → 세 줄. 경찰 + 경찰, 한 칸뿐, 목록에 없는 이름, null → `""`.
- [ ] **Step 2: 구현.** 다툼이 열리는 조건은 `evoked`가 있고(`Any`) 페르소나가 둘 이상인 것이다. 이때만 `WithConflict`와 안내 글과 `conflictExtraTokens`를 쓴다. `ActOn` 맨 앞에서 `ConflictText`가 비지 않으면 `LastConflict`에 담고 `[NPC 이름] 다툼:` 로그를 남긴다. 비면 나머지 답만 쓴다. `OptionsField`를 쓰던 곳은 `ForHistory`로 바꾼다. 목록을 지우는 정규식은 따옴표 안의 `]`를 건너뛰어야 한다.
- [ ] **Step 3: 개발자 보기.** `LastDeliberation` 라벨 바로 위에 같은 클래스(`node-dev`, `node-dev--thought`)로 `LastConflict`를 그린다.

```
장년기 경찰: 도둑질이다. 혼내야 한다
유년기 아들: 나도 과자 하나 못 먹어 봤다
→ 경찰 노릇도 지겹다. 못 들은 척하자
```

- [ ] **Step 4: 다시 실행해 통과.** 빈 시트 NPC의 스키마 문자열이 고치기 전 커밋의 것과 같은지도 비교한다.
- [ ] **Step 5: 커밋.** `M19a: persona conflict fields, parsing and developer view`

### Task 4: 새 단어와 경찰 프리셋

**Files:** Modify `Assets/Data/Dialogue/Words.txt`; Create `Assets/Data/Characters/TestCast/Police/JungHaesu.asset`, `PolicePreset.asset`; 씬의 `CastGenerator.presetLibrary`

**새 단어:** 각 범주의 끝에 더한다. 인물 `부모` / 장소 `학교` / 일과 생각 `결핍 사랑 법 일 잘못 벌 용서 배신 자유 희망 후회` / 행동 `떨어지다 울다` / 상태와 느낌 `외롭다 그립다 부럽다 부끄럽다 높다`. 속성은 없다.

**경찰 시트 (사용자 검토 대상)**

| 칸 | 내용 |
|---|---|
| 이름 | 정해수 |
| 소개 | 45세 남자. 직업은 경찰. 작은 마을 파출소에서 오래 일했다. 산장에 온 까닭: 휴가. 성격: 무뚝뚝함(말을 아낀다), 관찰력(남의 작은 행동을 눈여겨본다), 지침(나서기 전에 한 번 망설인다). |
| 비밀 | (비움) |
| 평소 집중도 | 0.5 |
| 말투 | 짧고 낮은 반말. 한 번에 1문장. |
| 믿는 것 | 훔친 사람은 벌을 받아야 한다. |
| 이제까지의 나 | 35, "경찰의 부패를 보고 회의가 들고 우울함" |

| 시기 | 갈래 | 페르소나 | 태그 | 관계 | 영향력 |
|---|---|---|---|---|---|
| 유년기 | 가족 | 아들 | 가족 3, 결핍 3, 아이 2 | +10 | 0.89 |
| 소년기 | 관계 | 학생 | 친구 1, 떨어지다 2 | 0 | 0.33 (약함) |
| 장년기 | 직업 | 경찰 | 훔치다 3, 범인 3, 법 2, 거짓말 1 | -10 | 1.00 |
| 장년기 | 관계 | 친구 | 같이 2, 약속 2 | 0 | 0.44 |

| 사건 | 언제 | 페르소나 | 그때의 감정 | 태그 |
|---|---|---|---|---|
| 배가 고파 가게에서 과자를 집었다가 쫓겨났고, 집에서도 혼났다 | 유년기 | 유년기 아들 | 서러웠다 | 가족, 배고프다, 훔치다, 결핍 |
| 학교 지붕에 올라갔다가 떨어져 죽을 뻔했다 | 소년기 | 소년기 학생 | 무서웠다 | 높다, 떨어지다, 무섭다 |
| 처음으로 도둑을 잡아 물건을 주인에게 돌려줬다 | 청년 시절 | 장년기 경찰 | 뿌듯했다 | 범인, 훔치다, 기쁘다 |
| 믿던 선배가 뒷돈을 받고 사건을 덮었다 | 작년 | 장년기 경찰 | 배신감이 들었다 | 법, 거짓말, 돈, 배신 |

```
결핍: 가족 3, 아이 2, @유년기 아들 3        범인: 훔치다 3, @장년기 경찰 2
가족: 결핍 3, 무섭다 2                      법: 범인 2, 거짓말 2, @장년기 경찰 2
아이: 결핍 2, 배고프다 1                    거짓말: 돈 2, 배신 3
배고프다: 결핍 3, 아이 2                    높다: 떨어지다 3, 무섭다 2
훔치다: 범인 3, 배고프다 1, @장년기 경찰 3  떨어지다: 높다 3, 무섭다 3
```

이 시트로 미리 잰 떠오름(Python, 감정 0):

| 들은 말 | 결과 |
|---|---|
| 배고프다 사과 훔치다 | 과자 0.58, 첫 도둑 0.52 → 유년기 아들과 장년기 경찰이 함께 떠오름 |
| 누구 열쇠 훔치다 | 첫 도둑 0.53만 |
| 높다 떨어지다 | 지붕 0.31 → 안 떠오름. 감정 -20 뒤 0.43, -40 뒤 0.56 → 떠오름 |
| 안녕 / 춥다 / 너 경찰 | 검색하지 않음 |
| 배고프다 음식 있다 | 과자 0.36 → 안 떠오름 |
| 나 배고프다 | 과자 0.44 → **떠오름** |

마지막 줄은 일상적인 말이라 경계에 있다. 문턱 0.4는 실제 로그를 보고 맞추기로 했으므로 그대로 두고 Task 5에서 따로 본다.

- [ ] **Step 1: `Words.txt`에 20개 더하기.** eval로 `WordDictionary.Parse`한 뒤 20개가 모두 `Contains`인지, `GrammarReader.SelfCheck`가 여전히 `True`인지 본다.
- [ ] **Step 2: 에셋 만들기.** `<S>/m18_setup.cs`를 본떠 시트와 프리셋을 만들고 `presetLibrary` 끝에 더한다(있던 것은 지우지 않는다). 씬을 저장한다.
- [ ] **Step 3: 확인.** 에셋으로 `PersonaRecall`을 만들어 경고 0개, 위 표의 값(오차 0.01). 판 구성 창의 목록에 정해수가 나온다.
- [ ] **Step 4: 커밋.** `M19a: police test preset and 20 new words`
- [ ] **Step 5: 사용자에게 시트를 보여 주고 고칠 것을 받는다.** 고치면 표의 값을 다시 잰다.

### Task 5: 완료 기준 시험과 문서

**Files:** Modify `Docs/GDD.md`, `Docs/PROGRESS.md`, `CLAUDE.md`

시험은 코드로 입력을 흉내 낸 것이라고 밝혀 보고한다. 한 번마다 Play를 새로 시작해 정해수 한 명만 넣고, 플레이어를 눈에 보이는 거리에 세운 뒤 말한다. 앞의 답이 맥락에 남으면 같은 시험이 아니기 때문이다. 떠오름, 다툼, 떠올린 수, 속뜻, 말, 행동, 걸린 시간을 한 줄로 모은다.

- [ ] **Step 1: 기준 1, 2.** 켠 채로 "배고프다 사과 훔치다" 10번. 과자 기억이 10번 모두 맨 앞(아니면 코드 오류). 장년기 경찰과 유년기 아들의 다툼 7번 이상, 그중 타협과 말·행동이 맞는 것 70% 이상.
- [ ] **Step 2: 기준 3.** `recallOn`만 끄고 10번. 두 묶음의 로그를 나란히 정리한다.
- [ ] **Step 3: 기준 4.** "안녕", "춥다", "너 이름 무엇", "나 배고프다", "배고프다 음식 있다"를 3번씩. 앞의 세 말에는 떠오름도 `voices` 칸도 없어야 한다. 뒤의 두 말은 결과를 그대로 보고한다.
- [ ] **Step 4: 기준 5.** "높다 떨어지다"를 새 판에서 한 번(안 떠오름). 다른 새 판에서 욕설에 해당하는 말로 호감 -20 이상을 만든 뒤 60초 안에 한 번(떠오름). LLM이 -20을 안 적으면 `ApplyRelation`을 직접 불러 만들고 그렇게 했다고 적는다.
- [ ] **Step 5: 기준 6.** 다툼 없는 차례와 다투는 차례의 걸린 시간을 따로 평균 낸다. 앞의 것이 지금(10~12초)과 견줄 만한지 본다.
- [ ] **Step 6: 기준 7.** 순종 프리셋과 옛 시험 판을 하나씩 골라 한마디씩 나누고, 채우기 NPC 한 명을 생성한다. 오류가 없고 요청에 `voices`와 `네 안의 여러 나`가 없어야 한다.
- [ ] **Step 7: 기준에 못 미치면** 프롬프트와 보기를 한 번에 하나씩 고쳐 다시 잰다. 세 번 고쳐도 안 되면 멈추고 로그와 함께 사용자에게 묻는다(다음 후보: 다툼을 꼭 쓰게 하기, 모델 바꾸기).
- [ ] **Step 8: 문서.** GDD에 R-037, R-037a, R-037c, 수치 O-022(쓰기 전에 번호가 비었는지 확인하고, 찼으면 다음 번호), R-032에 새 단어와 더하는 기준, 11장에 M19a와 M19b, 13장에 한 줄. PROGRESS에 결과 횟수와 남은 문제. CLAUDE.md에 한 줄: 시트의 페르소나·태그 사전·사건은 `PersonaRecall`이 찾고, 태그 사전은 LLM에 넘기지 않는다.
- [ ] **Step 9: 커밋하고 보고.** 사용자가 두 로그를 보고 M19b로 갈지 정한다. 합치기는 "확인했어, 합쳐줘" 뒤에만.
