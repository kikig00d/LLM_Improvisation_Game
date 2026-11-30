using System.Text;
using Improv.Characters.Speech;

namespace Improv.Characters.Sight
{
    /// <summary>
    /// 남의 시선을 내 눈으로 읽어 짧은 글로 만든다 (R-034, P-1, P-3).
    /// 말한 사람이 내게 안 보이면 아무것도 모른다. 보이면 그 사람의 시선이 나였는지, 내게 보이는 누구였는지만 안다.
    /// 그 시선을 어떻게 받아들일지는 정하지 않는다. 글은 사실뿐이고 해석은 LLM과 캐릭터의 몫이다 (R-034a).
    /// </summary>
    public static class GazeReading
    {
        /// <summary>들은 말 한 줄에 붙일 시선 단서. 붙일 게 없으면 "". 말을 들은 그 순간에 부른다.</summary>
        public static string SpeechCue(Vision listener, SightTarget me, SpeechEvent s)
        {
            if (listener == null || me == null || s.Speaker == null) return "";
            var speakerBody = s.Speaker.GetComponent<SightTarget>();
            bool see = listener.CanSee(speakerBody);
            bool atMe = s.GazeTarget == me;
            bool mutual = atMe && listener.GazeTarget() == speakerBody;
            string other = null;
            if (!atMe && s.GazeTarget != null && s.GazeTarget.isActiveAndEnabled && listener.CanSee(s.GazeTarget))
                other = s.GazeTarget.GetComponent<Speaker>()?.DisplayName;
            return Cue(see, atMe, mutual, s.Sidelong, other, s.GazeDown);
        }

        /// <summary>판정 표. 눈을 쓰지 않는 순수 함수라 자체 점검에서 그대로 부른다.</summary>
        public static string Cue(bool seeSpeaker, bool atMe, bool mutual, bool sidelong, string otherName, bool down)
        {
            if (!seeSpeaker) return "";
            if (atMe) return mutual ? "눈이 마주침" : sidelong ? "나를 흘끔 보며" : "나를 보며";
            if (!string.IsNullOrEmpty(otherName)) return $"{otherName} 쪽을 보며";
            if (down) return "눈을 내리깔고";
            return "다른 쪽을 보며";
        }

        /// <summary>판정 표를 예로 잰다. 틀린 줄이 있으면 false. script eval로 부른다.</summary>
        public static bool SelfCheck(out string report)
        {
            var sb = new StringBuilder();
            bool ok = true;
            void Expect(string label, string got, string want)
            {
                if (got != want) ok = false;
                sb.AppendLine($"{(got == want ? "통과" : "실패")} {label} → '{got}' (기대 '{want}')");
            }
            Expect("등 뒤에서 나를 보며 말함", Cue(false, true, false, false, null, false), "");
            Expect("나를 봄", Cue(true, true, false, false, null, false), "나를 보며");
            Expect("서로 봄", Cue(true, true, true, false, null, false), "눈이 마주침");
            Expect("곁눈으로 나를 봄", Cue(true, true, false, true, null, false), "나를 흘끔 보며");
            Expect("서미라를 봄", Cue(true, false, false, false, "서미라", false), "서미라 쪽을 보며");
            Expect("내게 안 보이는 사람을 봄", Cue(true, false, false, false, null, false), "다른 쪽을 보며");
            Expect("내리깔고 말함", Cue(true, false, false, false, null, true), "눈을 내리깔고");
            report = sb.ToString();
            return ok;
        }
    }
}
