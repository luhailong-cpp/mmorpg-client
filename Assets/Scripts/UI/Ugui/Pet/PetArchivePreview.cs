using System;
using System.Collections.Generic;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Pet
{
    /// <summary>Local art gallery. Selection never sends a summon request or changes server pet identity.</summary>
    public sealed class PetArchivePreview : MonoBehaviour
    {
        private Image _body;
        private TMP_Text _title, _status;
        private readonly Dictionary<string, UiTextButton> _actions = new();
        private QdaoActionResources.Lease _clip;
        private Battle2DRigRenderer _rigRenderer;
        private string _id, _direction = "E", _action;
        private float _elapsed;
        private UiTextButton _acquireButton;
        private Func<string, string> _acquireBlockedReason;
        private Func<string, bool> _isOwned;
        private string _notice;
        private bool _noticeWarning;
        public string SelectedId => _id;
        public string ActiveAction => _action;
        public Sprite CurrentSprite => _body != null ? _body.sprite : null;

        public void Build(Action<string> acquire = null, Func<string, string> acquireBlockedReason = null,
            Func<string, bool> isOwned = null)
        {
            var root = (RectTransform)transform;
            var plate = root.gameObject.AddComponent<Image>();
            plate.color = PetUiStyle.WindowPaper;
            plate.raycastTarget = true;
            QdaoUguiFactory.CreateText("GalleryTitle", root, 36f, 20f, 1240f, 52f,
                UiText.Get(UiTextIds.UI_PET_0001), 38f, PetUiStyle.FieldLabel);
            var close = Button("CloseGallery", 1730f, 20f, 150f, 52f, UiText.Get(UiTextIds.COMMON_CLOSE));
            close.Button.onClick.AddListener(() => gameObject.SetActive(false));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (acquire != null)
            {
                _acquireBlockedReason = acquireBlockedReason;
                _isOwned = isOwned;
                _acquireButton = Button("AcquirePet", 1300f, 20f, 390f, 52f, UiText.Get(UiTextIds.UI_PET_0002));
                _acquireButton.Button.onClick.AddListener(() => acquire(_id));
            }
#endif
            int index = 0;
            foreach (var entry in QdaoPetCatalog.Entries)
            {
                if (entry == null) continue;
                var id = entry.id;
                int row = index / 4, col = index % 4;
                var item = Button("Pet_" + id, 36f + col * 238f, 94f + row * 132f, 222f, 116f, entry.PlayerFacingName);
                item.Label.rectTransform.anchoredPosition = new Vector2(42f, 0f);
                item.Label.rectTransform.sizeDelta = new Vector2(164f, 116f);
                item.Label.fontSize = 26f;
                var portrait = QdaoUguiFactory.CreateImage("Portrait", item.Rect, 3f, 18f, 80f, 80f, QdaoPetCatalog.LoadPortrait(id));
                portrait.preserveAspect = true;
                item.Button.onClick.AddListener(() => Select(id));
                index++;
            }
            _title = QdaoUguiFactory.CreateText("SelectedPet", root, 1030f, 94f, 780f, 48f,
                string.Empty, 36f, PetUiStyle.FieldLabel, TextAlignmentOptions.Center);
            _body = QdaoUguiFactory.CreateImage("PetPreviewBody", root, 1110f, 140f, 620f, 500f, null);
            _body.preserveAspect = true;
            _body.raycastTarget = false;
            var east = Button("FaceEast", 1140f, 644f, 240f, 58f, UiText.Get(UiTextIds.UI_PET_0003));
            var west = Button("FaceWest", 1420f, 644f, 240f, 58f, UiText.Get(UiTextIds.UI_PET_0004));
            east.Button.onClick.AddListener(() => Face("E"));
            west.Button.onClick.AddListener(() => Face("W"));
            string[] actions = { "idle", "attack", "hit", "cast" };
            string[] labels = { UiText.Get(UiTextIds.UI_PET_0005), UiText.Get(UiTextIds.UI_PET_0006), UiText.Get(UiTextIds.UI_PET_0007), UiText.Get(UiTextIds.UI_PET_0008) };
            for (int i = 0; i < actions.Length; i++)
            {
                var action = actions[i];
                var button = Button("Preview_" + action, 1028f + i * 204f, 716f, 190f, 60f, labels[i]);
                button.Button.onClick.AddListener(() => Play(action));
                _actions.Add(action, button);
            }
            _status = QdaoUguiFactory.CreateText("DeliveryStatus", root, 36f, 782f, 1810f, 42f,
                string.Empty, 24f, PetUiStyle.HintText);
            if (QdaoPetCatalog.Entries.Count > 0) _id = QdaoPetCatalog.Entries[0].id;
            gameObject.SetActive(false);
        }

        private UiTextButton Button(string name, float x, float y, float w, float h, string label)
            => BattleUiWidgets.CreateTextButton(name, transform, x, y, w, h, label, 28f,
                PetUiStyle.ActionPlate, PetUiStyle.ActionText);

        public void Select(string id)
        {
            var entry = QdaoPetCatalog.Find(id);
            if (entry == null) return;
            Clear();
            _id = id;
            _notice = null;
            if (_title != null) _title.text = entry.PlayerFacingName;
            RefreshActions();
            RefreshAcquisition();
            Play("idle");
        }

        public void SetNotice(string value, bool warning = false)
        {
            _notice = value;
            _noticeWarning = warning;
            RefreshStatus();
        }

        private void RefreshAcquisition()
        {
            if (_acquireButton == null) return;
            string reason = _acquireBlockedReason?.Invoke(_id);
            _acquireButton.SetText(_isOwned?.Invoke(_id) == true ? UiText.Get(UiTextIds.UI_PET_0009) : UiText.Get(UiTextIds.UI_PET_0002));
            _acquireButton.SetInteractable(string.IsNullOrEmpty(reason));
            RefreshStatus(reason);
        }

        private void RefreshStatus(string blockedReason = null)
        {
            if (_status == null) return;
            _status.text = !string.IsNullOrEmpty(_notice) ? _notice : !string.IsNullOrEmpty(blockedReason)
                ? blockedReason : _acquireButton != null
                    ? UiText.Get(UiTextIds.UI_PET_0010)
                    : UiText.Get(UiTextIds.UI_PET_0011);
            _status.color = _noticeWarning && !string.IsNullOrEmpty(_notice) ? PetUiStyle.WarnText : PetUiStyle.HintText;
        }

        private void Face(string direction)
        {
            Clear();
            _direction = direction;
            RefreshActions();
            Play("idle");
        }

        private void RefreshActions()
        {
            var ready = new List<string>();
            var missing = new List<string>();
            foreach (var item in _actions)
            {
                bool available = QdaoPetCatalog.HasAction(_id, item.Key, _direction);
                item.Value.SetInteractable(available);
                (available ? ready : missing).Add(item.Value.Label.text);
            }
            if (_status != null) _status.text = UiText.Get(UiTextIds.UI_PET_0012) + string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), ready) +
                (missing.Count > 0 ? UiText.Get(UiTextIds.UI_PET_0013) + string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), missing) : string.Empty);
        }

        public bool Play(string action)
        {
            if (Qdao2DSkeletalRigCatalog.HasPetRig(_id))
            {
                if (_rigRenderer == null || _rigRenderer.CharacterId != _id)
                {
                    _rigRenderer?.Dispose();
                    _rigRenderer = Battle2DRigRenderer.TryCreatePet(_id, _body != null ? _body.rectTransform : null);
                }
                if (_rigRenderer != null)
                {
                    _rigRenderer.SetFacingEast(_direction != "W");
                    if (action == "attack") _rigRenderer.Controller?.PlayAttack(() => { if (_action == "attack") Play("idle"); });
                    else if (action == "cast") _rigRenderer.Controller?.PlayCast(() => { if (_action == "cast") Play("idle"); });
                    else if (action == "hit") _rigRenderer.Controller?.PlayHit();
                    else _rigRenderer.Controller?.PlayIdle();
                    if (_body != null) { _body.sprite = null; _body.enabled = false; }
                    var oldClip = _clip; _clip = null; oldClip?.Dispose();
                    _action = action;
                    _elapsed = 0f;
                    return true;
                }
                var portrait = QdaoPetCatalog.LoadPortrait(_id);
                if (portrait != null && _body != null)
                {
                    _body.sprite = portrait;
                    _body.enabled = true;
                    _action = action;
                    _elapsed = 0f;
                    return true;
                }
            }
            var next = QdaoPetCatalog.Acquire(_id, action, _direction);
            if (next == null) return false;
            var previous = _clip;
            _clip = next;
            _action = action;
            _elapsed = 0f;
            _body.sprite = next.Frames[0];
            _body.enabled = true;
            previous?.Dispose();
            return true;
        }

        private void Update()
        {
            RefreshAcquisition();
            if (_clip == null) return;
            _elapsed += Time.unscaledDeltaTime;
            if (_action != "idle" && _elapsed >= _clip.DurationSeconds) Play("idle");
            if (_clip != null) _body.sprite = _clip.FrameAt(_elapsed, _action == "idle");
        }

        private void OnEnable() { if (_body != null) Select(_id); }
        private void OnDisable() => Clear();
        private void OnDestroy() => Clear();
        private void Clear()
        {
            var rig = _rigRenderer;
            _rigRenderer = null;
            rig?.Dispose();
            if (_body != null) { _body.sprite = null; _body.enabled = false; }
            var previous = _clip;
            _clip = null;
            _action = null;
            previous?.Dispose();
        }
    }
}
