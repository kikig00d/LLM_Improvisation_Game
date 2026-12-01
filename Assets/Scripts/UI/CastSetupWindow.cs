using System.Collections.Generic;
using Improv.Npc;
using Improv.Npc.Generation;
using Improv.Player;
using UnityEngine;
using UnityEngine.UIElements;

namespace Improv.UI
{
    /// <summary>
    /// 판 구성 창 (GDD R-035). 판이 시작할 때 메이킹 창보다 먼저 뜬다.
    /// 두 칸을 따로 고른다: 채우기 NPC 수(무작위, 플레이어 시트의 영향 없음)와 프리셋 NPC(등록된 시트에서 한 명씩 넣고 뺌).
    /// 합은 씬의 NPC 몸 수까지다. "다음"을 누르면 CastGenerator.ConfirmSetup으로 넘기고, 그 뒤에 메이킹 창이 뜬다.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class CastSetupWindow : MonoBehaviour
    {
        // =====================================================================
        // #1. 상태
        // =====================================================================

        VisualElement overlay;
        ScrollView form;
        Label status;
        Button nextButton;

        CastGenerator generator;
        int fillers;
        readonly List<NpcCharacterSheet> chosen = new();
        readonly List<(Behaviour b, bool wasEnabled)> pausedControls = new();
        bool opened;

        // =====================================================================
        // #2. 유니티 생명주기
        // =====================================================================

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            overlay = root.Q("setup-overlay");
            form = root.Q<ScrollView>("setup-form");
            status = root.Q<Label>("setup-status");
            nextButton = root.Q<Button>("next-button");
            if (overlay == null || form == null || nextButton == null)
            {
                Debug.LogError("[CastSetupWindow] CastSetup.uxml에서 setup-overlay, setup-form, next-button을 찾지 못했습니다.", this);
                enabled = false;
                return;
            }
            nextButton.clicked += Confirm;
        }

        void Start() => generator = CastGenerator.Instance;

        // 생성기가 판 구성을 기다리면 연다. 판 구성을 끈 판에서는 뜨지 않는다.
        void Update()
        {
            if (opened || generator == null || !generator.WaitingForSetup) return;
            opened = true;
            fillers = generator.DefaultFillers;
            chosen.Clear();
            chosen.AddRange(generator.DefaultPresets);
            Clamp();
            Open();
        }

        void Open()
        {
            // 고르는 동안 플레이어 조작을 꺼 둔다 (메이킹 창, 관계도 창과 같은 목록).
            pausedControls.Clear();
            foreach (var b in FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
                if (b is PlayerInputDriver || b is PlayerClickInteraction || b is PlayerHoverFeedback || b is PlayerSpeechInput
                    || b is PlayerUseInput || b is PlayerGazeInput || b is GameSpeedInput || b is PlayerSleepInput)
                {
                    pausedControls.Add((b, b.enabled));
                    b.enabled = false;
                }
            overlay.style.display = DisplayStyle.Flex;
            Rebuild();
        }

        void Close()
        {
            overlay.style.display = DisplayStyle.None;
            foreach (var (b, wasEnabled) in pausedControls) if (b != null) b.enabled = wasEnabled;
            pausedControls.Clear();
        }

        void Confirm()
        {
            if (fillers + chosen.Count < 1) { status.text = "적어도 한 명은 넣어야 합니다."; return; }
            Debug.Log($"[판 구성] 채우기 NPC {fillers}명 + 프리셋 NPC {chosen.Count}명({string.Join(", ", chosen.ConvertAll(s => s.displayName))})", this);
            Close();
            generator.ConfirmSetup(fillers, chosen);   // 생성기가 이것을 기다리고 있다
        }

        // =====================================================================
        // #3. 화면 그리기
        // =====================================================================

        int Room => generator.BodyCount - chosen.Count - fillers;   // 남은 몸 수

        // 프리셋이 몸을 먼저 차지한다. 넘치면 채우기 수를 줄인다 (R-035).
        void Clamp() => fillers = Mathf.Clamp(fillers, 0, Mathf.Max(0, generator.BodyCount - chosen.Count));

        void Rebuild()
        {
            form.Clear();

            Section("채우기 NPC");
            var r = Row();
            Text(r, "무작위로 만들 사람");
            Small(r, "−", fillers > 0, () => { fillers--; Rebuild(); });
            Text(r, $"{fillers}명");
            Small(r, "+", Room > 0, () => { fillers++; Rebuild(); });

            Section("넣은 프리셋 NPC");
            if (chosen.Count == 0) Text(Row(), "아직 없습니다.");
            for (int i = 0; i < chosen.Count; i++)
            {
                var sheet = chosen[i];
                r = Row();
                Small(r, "빼기", true, () => { chosen.Remove(sheet); Rebuild(); });
                Text(r, $"{sheet.displayName}: {sheet.publicProfile}");
            }

            Section("넣을 수 있는 프리셋 NPC");
            var choices = generator.PresetChoices().FindAll(s => !chosen.Contains(s));
            if (choices.Count == 0) Text(Row(), "남은 프리셋이 없습니다. CastGenerator의 presetLibrary에 프리셋을 등록합니다.");
            foreach (var sheet in choices)
            {
                r = Row();
                // 몸이 모자라면 채우기 한 명을 프리셋에 넘긴다 (프리셋이 먼저).
                Small(r, "넣기", chosen.Count < generator.BodyCount, () => { chosen.Add(sheet); Clamp(); Rebuild(); });
                Text(r, $"{sheet.displayName}: {sheet.publicProfile}");
            }

            status.text = $"NPC 몸 {generator.BodyCount}개 중 {chosen.Count + fillers}명. 남는 몸은 산장에서 빠집니다.";
        }

        void Section(string text)
        {
            var l = new Label(text);
            l.AddToClassList("mk-section");
            form.Add(l);
        }

        VisualElement Row()
        {
            var r = new VisualElement();
            r.AddToClassList("mk-row");
            form.Add(r);
            return r;
        }

        static void Text(VisualElement row, string text)
        {
            var l = new Label(text);
            l.AddToClassList("mk-text");
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.flexShrink = 1;
            row.Add(l);
        }

        static void Small(VisualElement row, string text, bool on, System.Action click)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("mk-small");
            b.SetEnabled(on);
            row.Add(b);
        }
    }
}
