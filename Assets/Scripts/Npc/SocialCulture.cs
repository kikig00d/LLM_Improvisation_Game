using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Improv.Npc
{
    /// <summary>
    /// 산장의 문화 (R-033). 상황마다 이 산장 사람들이 "흔히" 기대하는 반응들이다.
    /// 심즈처럼 규칙("인사하면 인사해야 한다")이 아니라 환경으로 준다. 따를지 말지, 어떤 수를 둘지는
    /// 캐릭터의 성격·기분·관계·관습대로 LLM이 고른다 (R-016b, R-033b).
    /// C로 치면 struct { char* situation; char* ways[]; } 배열을 담은 설정 파일.
    /// </summary>
    [CreateAssetMenu(fileName = "SocialCulture", menuName = "Improv/Social Culture")]
    public class SocialCulture : ScriptableObject
    {
        [System.Serializable]
        public class Custom
        {
            [Tooltip("이럴 때. 예: 인사를 받으면")]
            public string situation;
            [Tooltip("흔한 반응들과 남에게 어떻게 보이는지. 예: 마주 인사한다(보통)")]
            public List<string> ways = new();
        }

        [TextArea(2, 4)] public string intro = "이 산장 사람들이 흔히 기대하는 예절이다. 규칙이 아니다.";
        public List<Custom> customs = new();

        /// <summary>프롬프트에 넣을 글. "- 인사를 받으면: 마주 인사한다(보통) / …"</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.AppendLine(intro);
            foreach (var c in customs)
                if (!string.IsNullOrWhiteSpace(c.situation) && c.ways.Count > 0)
                    sb.AppendLine($"- {c.situation}: {string.Join(" / ", c.ways)}");
            return sb.ToString();
        }
    }
}
