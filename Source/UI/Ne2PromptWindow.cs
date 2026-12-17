using UnityEngine;
using UnityEngine.UI;
using static NewEra2.UI.Ne2WindowFactory;

namespace NewEra2.UI
{
    internal sealed class Ne2PromptWindow : MonoBehaviour
    {
        internal const string WindowId = "ne2_ai_prompts";
        private static readonly string[] Topics = { "kingdom", "city", "actor", "tech", "clan" };
        private static Ne2PromptWindow _instance;
        private ScrollWindow _window;
        private Text _hint;
        private readonly KeyValueField[] _rows = new KeyValueField[Topics.Length];

        internal static void Open()
        {
            if (_instance == null)
            {
                var window = CreatePortraitWindow(WindowId, null, "iconAbout");
                _instance = window.gameObject.AddComponent<Ne2PromptWindow>();
                _instance.Build(window);
                ScrollWindow._all_windows[WindowId] = window;
                window.create();
            }
            ScrollWindow.showWindow(WindowId);
        }

        private void Build(ScrollWindow window)
        {
            _window = window;
            var content = window.transform_content;
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1f);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 6, 10);
            layout.spacing = 5f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _hint = CreateText("PromptHint", content, GetStatRowPrefab().name_text.fontSize, GoldAccentColor);
            for (int i = 0; i < Topics.Length; i++)
            {
                string topic = Topics[i];
                var row = CreateStatRow(content, "Prompt_" + topic);
                WrapStatRow(row);
                MakeRowClickable(row, () => CopyPrompt(topic));
                _rows[i] = row;
            }
        }

        private void OnEnable()
        {
            if (_window == null) return;
            FitPortrait((RectTransform)transform);
            _window.titleText.font = _hint.font = LocalizedTextManager.current_font;
            _window.titleText.text = Localize(WindowId);
            _hint.text = Localize("ne2.prompt.hint");
            for (int i = 0; i < Topics.Length; i++)
            {
                string key = "ne2.prompt." + Topics[i];
                BindStatRow(_rows[i], Localize(key) + "\n" + Localize(key + ".body"), Localize("ne2.export.copy"));
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
        }

        private void CopyPrompt(string topic)
        {
            string key = "ne2.prompt." + topic;
            string text = Localize("ne2.prompt.common") + "\n" + Localize(key + ".body");
            _hint.text = Localize(key) + " · " + Localize(HistoryExport.Copy(text));
        }
    }
}
