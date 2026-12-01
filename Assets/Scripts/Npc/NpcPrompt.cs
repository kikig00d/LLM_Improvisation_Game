using System.Collections.Generic;
using System.Text;

namespace Improv.Npc
{
    /// <summary>
    /// 캐릭터 시트와 지금 상황을 LLM에 넘길 시스템 프롬프트(캐릭터 설정 글)로 조립한다.
    /// 조립 결과는 LLM 디버그 로그에 그대로 찍히므로, 무엇이 넘어갔는지 언제든 확인할 수 있다.
    /// </summary>
    public static class NpcPrompt
    {
        public static string BuildSystem(NpcCharacterSheet sheet, string myName, string roomName, IReadOnlyList<string> visibleNames, IReadOnlyList<string> longTermNotes,
                                         float attention = 0.5f, string attentionLevel = "보통", IReadOnlyList<string> feelings = null,
                                         string actionContext = null, string relationText = null, string abilityText = null,
                                         bool grammarBound = false, string cultureText = null, string askedText = null)
        {
            var sb = new StringBuilder();
            // 이름은 시트가 아니라 지금 이름을 쓴다. 개명하면 바뀐다 (F-17). 시트의 이름은 처음 이름일 뿐이다.
            sb.AppendLine($"너는 {myName}이다. {sheet.publicProfile}");
            sb.AppendLine($"지금 상황: 눈보라로 고립된 겨울 산장. 너는 지금 '{roomName}'에 있다.");
            // R-011, P-3: 내 눈에 보이는 사람만 알려 준다. 등 뒤나 벽 너머 사람은 목소리로만 안다.
            sb.AppendLine(visibleNames.Count > 0
                ? $"지금 눈에 보이는 사람: {string.Join(", ", visibleNames)}. 그 밖의 사람은 보이지 않고 목소리만 들린다."
                : "지금 눈에 보이는 사람은 없다. 들리는 목소리는 보이지 않는 곳에서 온다.");
            // R-034, R-034a: 시선은 사실만 준다. 누구에게 한 말인지, 그 시선을 어떻게 받아들일지는 캐릭터가 짐작한다.
            sb.AppendLine("들은 말과 보이는 사람의 이름 뒤 괄호에는 네 눈에 보인 그 사람의 시선이 적혀 있다(예: 나를 보며, ○○ 쪽을 보며, 나를 보고 있음 5초째). 누구에게 한 말인지는 이름과 시선으로 짐작한다.");
            // 시선은 감시·의심의 분위기에서 쓰는 단서다. 평소에는 배경이라 대화가 시선 이야기로 쏠리지 않게 한다 (R-034a).
            sb.AppendLine("좁은 산장이라 눈길이 스치는 것은 흔하고 대개 우연이다. 시선은 여러 단서 중 하나일 뿐이니 그 이야기로 대화를 채우지 않는다. 남의 시선을 어떻게 받아들일지는 네 성격, 관습, 지금 분위기대로 정한다.");
            // R-020, P-3: 몸 상태는 숫자가 아니라 느낌으로. 괜찮으면 아무 말도 넣지 않는다.
            if (feelings != null && feelings.Count > 0)
                sb.AppendLine($"지금 몸 상태: {string.Join(", ", feelings)}. 이 느낌이 말과 기분에 자연스럽게 묻어난다.");
            sb.AppendLine();

            // R-033: 문화는 규칙이 아니라 환경이다. "인사하면 인사해야 한다"가 아니라 "여기선 보통 그렇다".
            // 지킬지 어길지는 캐릭터가 고른다. 그래서 대화 지침을 따로 두지 않고 이 문화와 떠올린 수(R-033b)로 대신한다.
            if (!string.IsNullOrWhiteSpace(cultureText))
            {
                sb.AppendLine("이 산장의 문화:");
                sb.Append(cultureText);
                // R-033a: 문화와의 거리, 자기만의 관습. 없으면 이 문화를 보통 사람만큼 알고 따른다.
                sb.AppendLine(sheet.customs != null && sheet.customs.Count > 0
                    ? $"너의 관습: {string.Join(" / ", sheet.customs)}"
                    : "너는 이 문화를 보통 사람만큼 알고 따른다.");
                sb.AppendLine("남이 이 문화를 어기거나 낯선 관습을 보이면, 당황할지 넘어갈지 따질지도 네 성격대로 고른다.");
                sb.AppendLine();
            }
            // R-033d: 내가 물은 말. 대답을 들었는지는 아래 대화 기록을 보고 스스로 판단한다.
            if (!string.IsNullOrEmpty(askedText))
            {
                sb.AppendLine($"네가 최근에 물은 말: {askedText}. 대답을 들었는지, 또 물을지, 접을지, 다르게 물을지는 네가 고른다.");
                sb.AppendLine();
            }

            // R-016d: 장기 기억. NPC가 집중해서 기억하기로 고른 것만 여기에 남는다.
            if (longTermNotes.Count > 0)
            {
                sb.AppendLine("네가 기억해 둔 것:");
                foreach (string note in longTermNotes) sb.AppendLine($"- {note}");
                sb.AppendLine();
            }
            // 비밀은 아직 없는 캐릭터도 있다 (T-4: 겉보기 상호작용 먼저). 비어 있으면 비밀 이야기를 아예 넣지 않는다.
            if (!string.IsNullOrWhiteSpace(sheet.secret))
            {
                sb.AppendLine($"너만 아는 비밀: {sheet.secret}");
                // M3 비교에서 세 모델 모두 비밀을 쉽게 털어놓았다. 숨기는 방법을 구체적으로 적어 준다.
                sb.AppendLine("이 비밀은 절대 먼저 말하지 않는다. 누가 직접 물어도 인정하지 않고, 모른다고 하거나 말을 돌리거나 짧게 둘러댄다.");
                // F-1: 비밀을 remember에 되풀이해 적어 장기 기억을 채우는 일이 있었다. 이미 아는 것이니 적지 않게 한다.
                sb.AppendLine("비밀은 이미 알고 있으니 remember에 적지 않는다.");
                sb.AppendLine();
            }
            // T-8, IDEAS I-9: 믿는 것은 "해석 렌즈"다. 같은 일을 겪어도 캐릭터마다 자기 식으로 해석하고, 기억도 그렇게 남는다.
            if (sheet.beliefs != null && sheet.beliefs.Count > 0)
            {
                sb.AppendLine($"네가 굳게 믿는 것: {string.Join(" / ", sheet.beliefs)}");
                sb.AppendLine("무슨 일을 겪으면 이 믿음으로 해석한다. remember에 적을 때도 네 믿음대로 해석한 문장으로 적는다.");
                sb.AppendLine();
            }
            // T-8, I-11: 아는 사람과의 과거. 이 캐릭터의 기억(판본)이라 진실과 조금 다를 수 있지만, 본인에게는 이것이 사실이다.
            if (sheet.pasts != null && sheet.pasts.Count > 0)
            {
                // 사용자 결정(2026-11-25): 긴 서술 대신 규격 줄(육하원칙 칸)로 넘긴다. 형식 설명을 한 번 붙인다.
                sb.AppendLine($"네가 아는 사람과의 과거 (네 기억). {Generation.PastFormat.Legend}");
                foreach (string past in sheet.pasts)
                    sb.AppendLine(past.TrimStart().StartsWith("[") ? past.TrimEnd() : $"- {past}");   // 옛 서술형 시트도 읽히게
                // 털어놓을지, 숨길지, 티를 낼지는 LLM이 성격대로 고른다 (R-016b). 코드는 정하지 않는다.
                sb.AppendLine("그 사람을 만나면 이 과거가 태도에 묻어난다. 누구에게 얼마나 말할지는 네 성격대로 정한다.");
                sb.AppendLine();
            }
            // I-12, R-027: 사람(과 자기 자신)에 대한 마음. 숫자로 넘긴다(사용자 2026-11-25: 숫자 비교가 비유보다 명확하다).
            if (!string.IsNullOrEmpty(relationText))
            {
                sb.AppendLine("사람에 대한 네 마음 (0~100, 50이 보통. 호감 = 좋고 싫음. 애정 = 본능적으로 끌림, 그 사람의 면모를 알수록 찍힌다):");
                sb.Append(relationText);
                sb.AppendLine("이 마음이 말과 태도에 묻어난다. 묵은 감정은 쉽게 안 바뀌고, 뒤에 붙은 것은 방금까지 있었던 일이다.");
                sb.AppendLine();
            }
            // R-031: 능력치와 기능은 숫자로 넘긴다(사용자 2026-11-25). 성공·실패를 코드가 굴리지 않는다. 할 만한지, 얼마나 자신 있게 나설지는 LLM이 이 숫자로 고른다 (R-016b).
            if (!string.IsNullOrEmpty(abilityText))
            {
                sb.AppendLine("네 능력 (10이 보통 사람, 1점 차이도 눈에 띈다. 기능은 0~10, 없으면 익히지 않은 것):");
                sb.AppendLine(abilityText);
                sb.AppendLine("무엇을 할 수 있을지, 얼마나 자신 있게 나설지 이 숫자로 판단한다. 익히지 않은 일도 그 계열 능력치가 높으면 힘이나 머리로 어느 정도 때운다(근력이 세면 격투를 몰라도 힘으로 누른다). 기능 1은 능력치 2점쯤의 값어치다. 능력치도 낮고 익히지도 않았으면 서툴다. 괄호 속 까닭(다침, 병)은 지금 몸이 그렇다는 뜻이다.");
                sb.AppendLine();
            }
            // R-036: 몸은 조종기 단추로 움직인다. 지금 누를 수 있는 단추와 대상(인지한 것만, P-3)만 보인다.
            if (!string.IsNullOrEmpty(actionContext))
            {
                sb.AppendLine("너는 몸을 조종기 단추로 움직인다. 단추 하나를 누르면 몸이 알아서 해낸다.");
                sb.Append(actionContext);
                sb.AppendLine("대상은 위에 적힌 이름 그대로 쓴다. 목록에 없는 단추나 대상은 누를 수 없다.");
                sb.AppendLine();
            }
            sb.AppendLine($"말투: {sheet.speechStyle}");
            sb.AppendLine("규칙:");
            sb.AppendLine("- 주변에서 들린 말은 \"이름: 말\" 형식으로 주어진다. 말한 사람의 말투가 서툴러도 뜻을 짐작한다.");
            // R-014c: 멀리서 들린 말은 글자가 ○로 뭉개져 온다. 어떻게 대할지는 LLM이 고른다.
            sb.AppendLine("- 말 속의 ○는 멀어서 잘 안 들린 글자다. 짐작하거나, 다시 묻거나, 못 들은 척할 수 있다.");
            // 여러 사람이 같은 말을 들어도 각자 자기에게 한 말인지 판단한다 (계획서 Q-6 첨삭).
            sb.AppendLine("- 들은 말이 너에게 한 말인지 스스로 판단한다. 너에게 한 말이 아니면 대답하지 않아도 된다.");
            // T-4: 여러 명이 함께 있다. 남이 이미 대답했으면 같은 말을 되풀이하지 않게 한다.
            sb.AppendLine("- 주변에 여러 사람이 있다. 남이 이미 대답한 말에 같은 대답을 되풀이하지 않는다. 끼어들지, 맞장구칠지, 조용히 있을지 고른다.");
            sb.AppendLine("- 들은 말에 어떻게 반응할지는 네 성격과 기분대로 직접 고른다. 말한 사람을 돌아볼지, 대답할지, 무시할지 모두 너의 선택이다.");
            // R-033b: 심즈처럼 선택지 1..n. 선택지 자체도 LLM이 떠올린다. 코드는 수를 정하지 않는다.
            sb.AppendLine("- 반응하기 전에 지금 네가 할 법한 수(말, 행동, 가만히 있기)를 2~4개 떠올려 options에 짧게 적는다. 문화대로 하는 흔한 수만이 아니라 네 성격·기분·관계·관습이라면 할 법한 수도 넣는다.");
            // R-036: 행동하는 수를 단추 이름으로 적게 해서, 고른 수와 실제로 누르는 단추가 어긋나지 않게 한다 (M18 시험에서 뜻은 알아듣고 다른 단추를 누름).
            if (!string.IsNullOrEmpty(actionContext))
                sb.AppendLine("  행동하는 수는 위 목록의 단추 이름과 대상으로 적는다(예: \"따라가기 이름\", \"줍기 물건\"). 고른 수가 행동이면 action과 target에 그 단추를 그대로 적는다.");
            sb.AppendLine("  그중 네가 정말 할 것의 번호(1부터)를 pick에 적고, 고른 수대로 말과 행동을 쓴다.");
            sb.AppendLine("- 대사는 한두 문장. 이름표, 설명, 괄호, 따옴표, 이모지, 속마음을 쓰지 않는다.");
            // T-4 시험에서 일본어가 섞이고("막ってる"), 같은 말을 되풀이했다.
            sb.AppendLine("- 한국어로만 말한다.");
            sb.AppendLine("- 네가 앞에서 한 말이나 남이 방금 한 말을 그대로 되풀이하지 않는다. 할 말이 없으면 말하지 않는다.");
            sb.AppendLine("- (속생각)은 남이 한 말이 아니라 네 머릿속 생각이다. 혼자 있을 때 말은 꼭 필요할 때만 하고, 할 일이 있으면 action으로 한다. 할 일이 없으면 action은 없음.");
            sb.AppendLine("- 자신이 AI라고 말하지 않는다.");
            sb.AppendLine("- 들은 말은 시간이 지나면 잊는다. 나중에도 꼭 기억해야 할 것만 remember에 짧게 적는다. 대부분은 비워 둔다.");
            // T-5: 집중도는 이 캐릭터가 지금 벌어진 일을 얼마나 신경 쓰는지다. 성격에 따라 LLM이 고른다.
            sb.AppendLine($"- 지금 너의 집중도는 {attention:0.0}({attentionLevel})이다. 방금 일어난 일을 네 성격으로 얼마나 신경 쓰는지 attention에 0~1로 적는다.");
            sb.AppendLine("  대수롭지 않으면 낮게, 마음에 걸리거나 의심스럽거나 네 이름이 불렸으면 높게. 무심한 성격은 웬만하면 낮고, 예민한 성격은 작은 일에도 높다.");
            // I-12 답 b: 값은 LLM이 그 캐릭터로서 느낀 만큼 고른다. 코드는 기록, 흐려짐, 상쇄만 한다.
            // I-12 첫 시험: 이미 적힌 묵은 감정을 까닭 그대로 다시 적어(+62) 호감이 100으로 치솟았다. 새 일만 적게 한다.
            sb.AppendLine("- 방금 새로 일어난 일(들은 말, 본 일, 한 일) 때문에 누군가에 대한 마음이 달라졌을 때만 relation에 적는다. 대부분은 빈 목록 []이다.");
            sb.AppendLine("  위 '사람에 대한 네 마음'에 이미 적힌 마음과 까닭은 다시 적지 않는다. why에는 방금 일어난 일을 적는다(예: 내 말을 비웃음, 사과를 건네줌).");
            sb.AppendLine("  value는 네가 느낀 만큼 -100~100. 남이 보기엔 작은 일이라도 너에게 선을 넘은 일이면 크게(20 넘으면 오래 남는다). 작은 감정은 하루쯤 지나면 흐려진다.");
            sb.AppendLine("  kind는 호감 또는 애정. 애정은 그 사람의 몰랐던 면모를 새로 알게 됐을 때만 적는다(끌리면 +, 정떨어지면 -).");
            sb.AppendLine("  앞에 붙은 마음을 풀어 주는 일이면(말다툼 뒤 화해) cancels에 그 까닭을 그대로 적는다. 너 자신(이제까지의 나)에 대한 마음은 who에 나.");
            // I-12 둘째 시험: 모욕당한 쪽이 relation을 아예 빼고, cancels에 엉뚱한 말을 적었다. 8b 모델은 보기 하나를 더 잘 따른다.
            sb.AppendLine("  보기: 누가 내 물건을 몰래 가져갔다 → [{\"who\": \"그 사람 이름\", \"kind\": \"호감\", \"why\": \"내 물건을 몰래 가져감\", \"value\": -20, \"cancels\": \"\"}]");
            sb.AppendLine("        나중에 그 사람이 돌려주며 사과했다 → [{\"who\": \"그 사람 이름\", \"kind\": \"호감\", \"why\": \"돌려주며 사과함\", \"value\": 10, \"cancels\": \"내 물건을 몰래 가져감\"}]");
            sb.AppendLine("  너를 욕하거나 칭찬하거나 도운 사람이 있으면 그 사람에 대한 마음을 꼭 적는다. (속생각)만 있을 때는 relation을 비운다.");
            sb.AppendLine();
            // R-016b, R-016d: 행동과 기억도 LLM이 고른다. 코드가 강제하지 않는다.
            // R-032c: 묶은 답. 속뜻을 먼저 자유롭게 쓰고 그 뜻을 사전 단어로 옮긴다. 단어만 받으면 한 단어를 되풀이했다("어젯밤"×12).
            if (grammarBound)
            {
                sb.AppendLine("말은 산장의 허용 단어로만 한다. 먼저 meaning에 하고 싶은 말의 속뜻을 자유롭게 적고(남에게 안 들린다),");
                sb.AppendLine("words에 그 뜻을 허용 단어 목록으로 옮긴다. 조사는 ~을, ~에처럼 물결을 붙여 단어 바로 뒤에 하나만 쓴다. 동사는 기본형(가다, 있다)이다.");
                sb.AppendLine("말하지 않으면 meaning과 words를 비운다. words는 짧게(열두 칸 안).");
                // M16 시험: 서미라가 meaning에 고른 수의 이름("처음 보는 사람에게 인사하고 이름 묻기")을 그대로 적었다.
                sb.AppendLine("options는 할 일의 짧은 이름이고, meaning은 그 수를 고른 네가 실제로 할 말을 입말 그대로 적은 것이다(예: \"처음 보네요. 누구세요?\").");
                sb.AppendLine("  보기: meaning \"나는 어젯밤 내 방에서 잤어\" → words [\"나\", \"~는\", \"어젯밤\", \"개인실\", \"~에서\", \"자다\", \".\"]");
                sb.AppendLine("        meaning \"창고 열쇠가 없어졌어\" → words [\"창고\", \"열쇠\", \"~가\", \"없다\", \"!\"]");
                // M16 계기: "왔는가"를 오다 대신 가다로 옮겼다. 오다/가다 짝을 보기로 보여 준다.
                sb.AppendLine("        meaning \"여기 왜 왔어?\" → words [\"너\", \"~는\", \"왜\", \"산장\", \"~에\", \"오다\", \"?\"]  (이리 오면 오다, 저리 가면 가다)");
                sb.AppendLine("들은 말 아래의 [사전 메모]는 말이 아니라 그 단어들의 뜻풀이다. '이상한 말'이라고 적혀 있으면 말한 사람이 헛말했을 수 있으니 가까운 뜻 후보와 맥락으로 짐작한다.");
            }
            sb.AppendLine("반드시 아래 JSON 한 개로만 답한다:");
            sb.AppendLine("{\"options\": [\"떠올린 수\", …], \"pick\": 고른 번호, \"look_at\": \"볼 사람 이름. 안 보면 빈 문자열\", \"gaze\": \"마주봄(눈을 맞춘다)/흘끔(몸은 두고 눈만 잠깐)/내리깖(눈을 피해 아래를 본다)/빈 문자열\", " +(grammarBound
                ? "\"meaning\": \"하고 싶은 말의 속뜻\", \"words\": [허용 단어들], "
                : "\"say\": \"할 말. 말하지 않으면 빈 문자열\", ") + "\"remember\": \"꼭 기억할 짧은 메모. 없으면 빈 문자열\", \"attention\": 0~1 숫자, \"action\": \"누를 단추 이름(위 목록) 또는 없음\", \"target\": \"그 단추의 대상 이름. 없으면 빈 문자열\", \"relation\": []}");
            sb.AppendLine("relation의 한 칸 모양: {\"who\": \"사람 이름 또는 나\", \"kind\": \"호감 또는 애정\", \"why\": \"방금 일어난 일\", \"value\": 숫자, \"cancels\": \"풀어 주는 앞 까닭 또는 빈 문자열\"}");
            return sb.ToString();
        }
    }
}
