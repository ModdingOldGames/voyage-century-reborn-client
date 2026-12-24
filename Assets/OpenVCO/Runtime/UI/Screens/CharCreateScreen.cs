using System.Collections.Generic;
using System.Linq;
using OpenVCO.Client;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Character creation as the 0.70 Login.dll runs it (live captures audit/screenshots/102-v070-live 03-create, 03b-create):
    /// step 1 "Please select a character" shows the four archetypes of scenes/Login.ini Role0-3 (man and woman of both skin
    /// groups) at rolepos1 pos00..03 on the stern deck, seen from the creation camera, with Previous / Next bottom right.
    /// As the 2007 client stages it (reference recording 2026-10-26) they idle in everyday poses (thinking by the barrel,
    /// working at the crates, leaning on the stern cabinet, looking out from the poop deck) and the camera stays put:
    /// clicking one (or Next) walks it up to the showcase spot in front of the camera, where it turns to the camera, and
    /// Previous (or a click on another) walks it back. It opens the appearance panel
    /// (Other_00000520): the archetype's introduction (playerintro.ini [n] intro), Character Name, hair colour and face arrows,
    /// the starting skills (Voyage, Eloquence, Sea Battle, Bare-handed Fighting, Falchion, Axe, Shooting at 1) and Previous /
    /// Next along the bottom. OpenVCO additions in the same style at the top of the skill list: hair style when available and, for women
    /// with character packs installed, Model (a pack brings its own face and hair: those rows lock). Dragging on the
    /// character turns it, the wheel zooms from the original framing to the face. 1.21 adds the birthplace chart
    /// (Other_00000521, control.ini [Other_00000537], city.ini). Choices are indices into the server's CreateInfo tables.
    /// </summary>
    public sealed class CharCreateScreen : UiScreen
    {
        VcoWindow _w;
        RectTransform _create, _birth, _skills, _content, _pick, _marker;
        InputField _name;
        Text _intro, _cityText, _hairText, _modelText;
        /// <summary>0 = the native look, else 1 + index into _packs (installed character packs of the archetype's sex).</summary>
        int _model;
        List<CharacterPack> _packs = new List<CharacterPack>();
        RectTransform _cityButtons;
        int _role, _face, _hair, _hairColor, _city, _step, _hover = -1;
        bool _canPick;
        Vector2 _lastMouse;
        CreateInfoMessage _info;
        const int HairColors = 5;
        const int PickStep = -1, PanelStep = 0, BirthStep = 1;

        /// <summary>The starting skills of the create packet in its order (the 0x0c skill indices 0..n; server creation.json).</summary>
        static readonly string[] StartingSkills =
            { "SKILL_NAVIGATE", "SKILL_SPEECHCRAFT", "SKILL_SEABATTLE", "SKILL_HAND", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" };

        public override void Enter()
        {
            _info = Flow.CreateInfo;
            _w = VcoUi.Open("charcreate");
            if (_w == null || _info == null) return;
            LoginStage.Show(LoginStage.Shot.Deck);
            // the stage is still being revealed (a quick login): the characters come in with it, not after it
            int shownFrom = Time.frameCount;
            SceneReveal.Extend("creation characters", () => Time.frameCount > shownFrom + 1 && CharacterPreview.Settled, () => "character models");
            LoginStage.CreateZoom = LoginStage.CreateRest;
            _w.Draggable = false;
            _create = _w.Find("wndCreate");
            _birth = _w.Find("wndBirthplace");
            // the two step panels both name their buttons btnOk (PREVIOUS) / btnCancel (NEXT)
            Bind(_create, "btnOk", () => { if (_canPick) Step(PickStep); else Flow.CancelCreate(); });
            // 0.70 has no birthplace step (control.ini lost Other_00000521 / Other_00000537; its 0x03 carries no city):
            // NEXT creates the character right away
            Bind(_create, "btnCancel", () => { if (_birth == null) Create(); else Step(BirthStep); });
            Bind(_birth, "btnOk", () => Step(PanelStep));
            Bind(_birth, "btnCancel", Create);
            // 0.70 places Previous / Next at the bottom of the panel (03b-create: Previous ~757,620, Next ~937,620)
            MoveTo("btnOk", 757, 620);
            MoveTo("btnCancel", 937, 620);
            _w.On("btn_PreHair", () => { if (!Locked("hairColor")) _hairColor = (_hairColor + HairColors - 1) % HairColors; Changed(); });
            _w.On("btn_NextHair", () => { if (!Locked("hairColor")) _hairColor = (_hairColor + 1) % HairColors; Changed(); });
            _w.On("btn_PreHead", () => { if (!Locked("face")) _face = NextFace(-1); Changed(); });
            _w.On("btn_NextHead", () => { if (!Locked("face")) _face = NextFace(1); Changed(); });
            SetupName();
            _w.SetVisible("listRoleIntro", true);
            var intro = _w.Find("listRoleIntro");
            if (intro != null)
            {
                _intro = UiKit.Label(intro, 6, 4, 280, 82, "", 11, UiStyle.Text, TextAnchor.UpperLeft, "intro", true);
                _intro.raycastTarget = false;
                _intro.verticalOverflow = VerticalWrapMode.Truncate;
            }
            _skills = _w.Find("listSkills");
            if (_skills != null)
            {
                _content = UiKit.ScrollList(_skills, 0, 0, _skills.rect.width, _skills.rect.height, out _, "skillList");
            }
            BuildPick();
            CharacterPacks.Rescan();
            BuildCities();
            // the 3D front end has the deck places: start by picking an archetype; without them (no Login.dll frames) the panel
            _canPick = LoginStage.Instance != null && LoginStage.Instance.HasFrames && _info.Roles.Count > 0;
            if (_canPick) Step(PickStep);
            else Pick(0);
        }

        static void Bind(RectTransform panel, string control, System.Action action)
        {
            var b = panel != null ? panel.Find(control)?.GetComponent<Button>() : null;
            if (b == null) return;
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => action());
        }

        /// <summary>Moves a window control so its centre is at (cx, cy) of the 1024x768 layout.</summary>
        void MoveTo(string control, float cx, float cy)
        {
            var rt = _w.Find(control);
            if (rt == null) return;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var canvas = rt.GetComponentInParent<Canvas>();
            float scale = canvas != null ? canvas.scaleFactor : 1f;
            // current centre in layout pixels (top-left origin)
            var centre = (corners[0] + corners[2]) * 0.5f;
            float x = centre.x / scale, y = (Screen.height - centre.y) / scale;
            rt.anchoredPosition += new Vector2(cx - x, -(cy - y));
        }

        /// <summary>The name box covers the bar right of the "Character Name" art; a click anywhere on the bar focuses it, and
        /// it keeps the keyboard while the panel is up (the arrows and the list take the mouse only).</summary>
        void SetupName()
        {
            _name = _w.Get<InputField>("inputName");
            if (_name == null) return;
            _name.characterLimit = 16;
            _name.text = "";
            var rt = (RectTransform)_name.transform;
            var r = _w.Find("inputName");
            if (r != null) rt = r;
            float oldWidth = rt.rect.width;
            const float width = 147f, height = 22f;
            rt.sizeDelta += new Vector2(width - rt.rect.width, height - rt.rect.height);
            rt.anchoredPosition += new Vector2(-5.5f + (rt.pivot.x - 0.5f) * (width - oldWidth), 0);
            var bar = UiKit.Node(rt.parent, "nameBar", 0, 0, 270, 24);
            bar.anchorMin = bar.anchorMax = rt.anchorMin;
            bar.pivot = new Vector2(1f, 0.5f);
            bar.anchoredPosition = rt.anchoredPosition + new Vector2((1f - rt.pivot.x) * width, (0.5f - rt.pivot.y) * height);
            var img = UiKit.Paint(bar.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            var b = bar.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => _name.ActivateInputField());
            bar.SetSiblingIndex(rt.GetSiblingIndex());
        }

        // ---- step 1: the archetypes on the deck -------------------------------------------------------------------------

        void BuildPick()
        {
            _pick = UiKit.Node(_w.transform, "pickStep", 0, 0, 1024, 768);
            // DLJM02 art as on the 0.70 deck (91-v070-visual/01-front/06-create-panel): prompt 34,92, Previous 748,679, Next 862,679
            CharSelectScreen.PleaseSelect(_pick);
            UiKit.ArtButton(_pick, 748, 679, "Other_00000254_Other_00000635", "Other_00000254_Other_00000636", "Other_00000254_Other_00000637",
                null, "Previous", PickPrevious, "btnPickPrevious");
            UiKit.ArtButton(_pick, 862, 679, "Other_00000254_Other_00000626", "Other_00000254_Other_00000627", "Other_00000254_Other_00000628",
                "Other_00000254_Other_00000629", "Next", () => Pick(_hover >= 0 ? _hover : _role), "btnPickNext");
            _marker = UiKit.Node(_pick, "marker", 0, 0, 30, 30);
            var t = UiKit.Text(_marker.gameObject, "▼", 22, UiStyle.Gold, TextAnchor.MiddleCenter);
            t.raycastTarget = false;
            _marker.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);
        }

        void PickPrevious()
        {
            // an empty account came here straight from the server list (0.70: the deck is its character select)
            bool empty = Flow.Characters?.Slots == null || Flow.Characters.Slots.All(s => s == null);
            if (empty) Flow.BackToLogin(); else Flow.CancelCreate();
        }

        /// <summary>The archetype's default look (first face and body of its role word) for step 1.</summary>
        CharacterSlotInfo Archetype(int role)
        {
            int sex = _info.Roles[role].Sex;
            int face = 0, body = 0;
            foreach (var f in _info.Faces) if (f.Sex == sex) { face = f.Id; break; }
            foreach (var b in _info.Bodies) if (b.Sex == sex) { body = b.Id; break; }
            return new CharacterSlotInfo { Name = "", Role = _info.Roles[role].Id, Face = face, Body = body };
        }

        /// <summary>QA (AgentBridge "flow pick"): chooses an archetype as a click on it would.</summary>
        public void QaPick(int role) => Pick(role);

        void Pick(int role)
        {
            _role = Mathf.Clamp(role, 0, Mathf.Max(0, _info.Roles.Count - 1));
            _face = NextFace(0);
            _hair = 0;
            _hairColor = 0;
            _model = 0;
            LoginStage.CreateZoom = LoginStage.CreateRest;
            CharacterPreview.ResetTurn();
            BuildList();
            Step(PanelStep);
            if (_name != null) _name.ActivateInputField();
        }

        // ---- step 2: the panel ---------------------------------------------------------------------------------------------

        void BuildList()
        {
            if (_content == null) return;
            UiKit.Clear(_content);
            _hairText = _modelText = null;
            RefreshPacks();
            if (_packs.Count > 0)
                _modelText = ArrowRow("Model", () => { StepModel(1); Changed(); }, () => { StepModel(-1); Changed(); });
            _hairText = ArrowRow("Hair", () => StepHair(1), () => StepHair(-1));
            int count = Mathf.Min(StartingSkills.Length, _info.SkillCount > 0 ? _info.SkillCount : StartingSkills.Length);
            for (int i = 0; i < count; i++) SkillRow(StartingSkills[i]);
        }

        Text ArrowRow(string caption, System.Action next, System.Action prev)
        {
            var row = new GameObject("row" + caption, typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(_content, false);
            row.gameObject.AddComponent<LayoutElement>().minHeight = 34;
            var left = VcoUi.Sprites.Draw("Other_00000243");
            var right = VcoUi.Sprites.Draw("Other_00000246");
            UiKit.Label(row, 8, 9, 50, 16, caption, 13, UiStyle.Gold, TextAnchor.UpperLeft, "cap" + caption).raycastTarget = false;
            UiKit.IconButton(row, 60, 0, 26, 32, left ?? UiStyle.ArrowLeft, prev, "prev" + caption);
            var value = UiKit.Label(row, 90, 9, 120, 16, "", 13, UiStyle.Text, TextAnchor.UpperCenter, "val" + caption);
            value.raycastTarget = false;
            UiKit.IconButton(row, 214, 0, 26, 32, right ?? UiStyle.ArrowRight, next, "next" + caption);
            return value;
        }

        /// <summary>A starting-skill row as the original list: icon, name, level 1.</summary>
        void SkillRow(string key)
        {
            var row = new GameObject(key, typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(_content, false);
            row.gameObject.AddComponent<LayoutElement>().minHeight = 46;
            // draw.ini [SKILL_xxx_icon] (skill.ini lists them), the pictures of the original list
            var icon = VcoUi.Sprites.Draw(key + "_icon") ?? UiData.SkillIcon(key);
            if (icon != null) UiKit.Image(row, "icon", 4, 3, 40, 40, icon);
            var name = UiKit.Label(row, 50, 14, 150, 18, UiText.Skill(key), 13, new Color32(150, 190, 140, 255), TextAnchor.UpperLeft, "name");
            name.fontStyle = FontStyle.Bold;
            name.raycastTarget = false;
            UiKit.Label(row, 210, 14, 26, 18, "1", 13, new Color32(150, 190, 140, 255), TextAnchor.UpperRight, "level").raycastTarget = false;
        }

        /// <summary>The role's wire word: (archetype group &lt;&lt; 24) | sex. Faces and bodies match it whole.</summary>
        int Sex => _info.Roles.Count > 0 ? _info.Roles[_role].Sex : 0;
        int SexLow => Sex & 0xff;
        int Group => (Sex >> 24) & 0xff;
        /// <summary>Birthplaces are listed once per archetype group (high byte of the city word), as Login.dll filters them.</summary>
        bool CityFits(int i) => i >= 0 && i < _info.Cities.Count && ((_info.Cities[i].Sex >> 24) & 0xff) == Group;

        /// <summary>The next head of the archetype (faces of its role word only, as the original arrows).</summary>
        int NextFace(int dir)
        {
            var faces = _info.Faces;
            if (faces.Count == 0) return 0;
            int i = dir == 0 ? -1 : _face;
            for (int n = 0; n < faces.Count; n++)
            {
                i = (i + (dir == 0 ? 1 : dir) + faces.Count) % faces.Count;
                if (faces[i].Sex == Sex) return i;
            }
            return 0;
        }

        void BuildCities()
        {
            if (_birth == null) return;
            _cityButtons = UiKit.Node(_birth, "cities", 0, 0, 442, 490);
            var ini = UiText.IniOf("control.ini")?.GetSection("Other_00000537");
            for (int i = 0; i < _info.Cities.Count; i++)
            {
                int index = i, id = _info.Cities[i].Id;
                string pos = ini?.Get(id.ToString());
                float x = 40 + (i % 5) * 70, y = 60 + i / 5 * 30;
                if (pos != null)
                {
                    var p = pos.Split(',');
                    if (p.Length >= 2 && float.TryParse(p[0], out float px) && float.TryParse(p[1], out float py)) { x = px; y = py; }
                }
                var marker = UiKit.IconButton(_cityButtons, x - 8, y - 8, 16, 16, UiStyle.Circle, () => { _city = index; Changed(); }, "city" + id);
                marker.GetComponent<Image>().color = new Color(0.55f, 0.12f, 0.08f, 0.95f);
                UiKit.Label(marker.transform, 14, -1, 120, 16, CityName(id), 12, new Color32(60, 30, 10, 255), TextAnchor.UpperLeft, "name").GetComponent<Shadow>().effectColor = new Color(1, 0.9f, 0.7f, 0.6f);
            }
            _cityText = UiKit.Label(_birth, 66, 318, 312, 98, "", 11, UiStyle.Text, TextAnchor.UpperLeft, "cityText", true);
            _cityText.verticalOverflow = VerticalWrapMode.Truncate;
        }

        static string CityName(int id) => UiText.Ini("city.ini", id.ToString()) ?? ("City " + id);

        void Step(int step)
        {
            _step = step;
            if (_pick != null) _pick.gameObject.SetActive(step == PickStep);
            if (_birth != null) _birth.gameObject.SetActive(step == BirthStep);
            if (_create != null) _create.gameObject.SetActive(step != PickStep);
            if (step == PickStep)
            {
                _hover = -1;
                var roles = new List<CharacterSlotInfo>();
                for (int i = 0; i < Mathf.Min(4, _info.Roles.Count); i++) roles.Add(Archetype(i));
                CharacterPreview.ShowCandidates(roles);
                return;
            }
            Changed();
        }

        /// <summary>The chosen character pack, or null for the native look.</summary>
        CharacterPack Pack => _model > 0 && _model <= _packs.Count ? _packs[_model - 1] : null;
        bool Locked(string row) => Pack != null && Pack.Locks(row);

        void StepModel(int dir)
        {
            int n = _packs.Count + 1;
            _model = ((_model + dir) % n + n) % n;
        }

        /// <summary>Packs of the archetype's sex; the choice is kept by id.</summary>
        void RefreshPacks()
        {
            string chosen = Pack?.Id;
            bool female = SexLow != 0;
            _packs = CharacterPacks.All.Where(p => p.Female == female).ToList();
            int i = chosen == null ? -1 : _packs.FindIndex(p => p.Id == chosen);
            _model = i >= 0 ? i + 1 : 0;
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var f = FindDeep(root.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        void Lock(string control, bool locked)
        {
            var t = (Transform)_w.Find(control) ?? FindDeep(_content, control);
            if (t == null) return;
            var b = t.GetComponent<Button>();
            if (b != null) b.interactable = !locked;
            var img = t.GetComponent<Image>();
            if (img != null) { var c = img.color; c.a = locked ? 0.35f : 1f; img.color = c; }
        }

        int FaceId => _info.Faces.Count > 0 ? _info.Faces[_face].Id : 0;

        void StepHair(int direction)
        {
            if (Locked("hair")) return;
            _hair = ActorFactory.Instance.HairStyle(FaceId, _hair, direction);
            Changed();
        }

        void Changed()
        {
            if (_info == null || _step == PickStep) return;
            RefreshPacks();
            _hair = ActorFactory.Instance.HairStyle(FaceId, _hair);
            if (_hairText != null)
            {
                _hairText.transform.parent.gameObject.SetActive(ActorFactory.Instance.HairStyle(FaceId, _hair, 1) != _hair);
                _hairText.text = Locked("hair") ? "Model's own" : "Style " + (_hair + 1);
            }
            if (_modelText != null) _modelText.text = Pack != null ? Pack.Name : "Original";
            Lock("btn_PreHead", Locked("face")); Lock("btn_NextHead", Locked("face"));
            Lock("btn_PreHair", Locked("hairColor")); Lock("btn_NextHair", Locked("hairColor"));
            Lock("prevHair", Locked("hair")); Lock("nextHair", Locked("hair"));
            int cityId = _info.Cities.Count > 0 ? _info.Cities[Mathf.Clamp(_city, 0, _info.Cities.Count - 1)].Id : 0;
            string city = CityName(cityId);
            // playerintro.ini [n] intro: the introduction of Login.ini Role n (spaces stored as 0x03)
            if (_intro != null)
                _intro.text = UiText.Ini("playerintro.ini", "intro", _role.ToString())?.Replace('\u0003', ' ')
                              ?? "A young seafarer of the sixteenth century, ready to trade, fight and explore across the seas.";
            if (_cityText != null) _cityText.text = "<b><color=#ffd66e>" + city + "</color></b>\n" + (UiText.Ini("city.ini", (cityId + 1).ToString()) ?? "");
            if (!CityFits(_city)) for (int i = 0; i < _info.Cities.Count; i++) if (CityFits(i)) { _city = i; break; }
            if (_cityButtons != null)
                for (int i = 0; i < _cityButtons.childCount && i < _info.Cities.Count; i++) _cityButtons.GetChild(i).gameObject.SetActive(CityFits(i));
            if (_cityButtons != null)
                for (int i = 0; i < _cityButtons.childCount; i++)
                    _cityButtons.GetChild(i).GetComponent<Image>().color = i == _city ? new Color(1f, 0.8f, 0.2f, 1f) : new Color(0.55f, 0.12f, 0.08f, 0.95f);
            var preview = new CharacterSlotInfo
            {
                Name = "",
                Role = _info.Roles.Count > 0 ? _info.Roles[_role].Id : 3001001,
                Face = FaceId,
                Body = BodyFor(_info.Bodies),
                Hair = _hair,
                HairColor = _hairColor,
            };
            // on the deck the chosen archetype walks up to the showcase spot in this look (the others keep their places)
            if (_canPick) CharacterPreview.Feature(_role, preview, Pack?.Id, _step == BirthStep ? -0.16f : 0f);
            else CharacterPreview.Show(preview, _step == BirthStep ? -0.16f : 1.15f, Pack?.Id, -1);
        }

        int BodyFor(IReadOnlyList<IdSex> bodies)
        {
            foreach (var b in bodies) if (b.Sex == Sex) return b.Id;
            return bodies.Count > 0 ? bodies[0].Id : 0;
        }

        public override void Tick()
        {
            if (_w == null || _info == null) return;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var cam = Camera.main;
            bool overUi = VcoUi.PointerOverUi;
            if (_step == PickStep)
            {
                _hover = mouse != null && cam != null && !overUi ? CharacterPreview.CandidateAt(cam.ScreenPointToRay(mouse.position.ReadValue())) : -1;
                int shown = _hover >= 0 ? _hover : -1;
                var top = shown >= 0 ? CharacterPreview.CandidateTop(shown) : null;
                if (_marker != null)
                {
                    _marker.gameObject.SetActive(top.HasValue && cam != null);
                    if (top.HasValue && cam != null)
                    {
                        var sp = cam.WorldToScreenPoint(top.Value);
                        var canvas = _marker.GetComponentInParent<Canvas>();
                        float scale = canvas != null ? canvas.scaleFactor : 1f;
                        _marker.anchoredPosition = new Vector2(sp.x / scale - 15, -(Screen.height - sp.y) / scale + 15);
                    }
                }
                if (mouse != null && mouse.leftButton.wasPressedThisFrame && _hover >= 0) Pick(_hover);
                return;
            }
            if (_step != PanelStep) return;
            // keep the keyboard on the name box (it is the only text field; arrows and lists take the mouse only)
            bool held = mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed);
            if (_name != null)
            {
                // the legacy InputField selects all on focus: put the caret back at the end so typing goes on the name
                if (_refocused && _name.isFocused)
                {
                    int end = _name.text.Length;
                    _name.caretPosition = end;
                    _name.selectionAnchorPosition = end;
                    _name.selectionFocusPosition = end;
                    _name.ForceLabelUpdate();
                    _refocused = false;
                }
                if (!_name.isFocused && !held && !Ui.Panel<MessageBoxPanel>().IsOpen) { _name.ActivateInputField(); _refocused = true; }
            }
            if (mouse == null) return;
            // a click on another archetype on the deck chooses it (it walks up, this one walks back); a drag on the
            // character turns it, the wheel zooms between the whole figure and the face
            var pos = mouse.position.ReadValue();
            if (_canPick && mouse.leftButton.wasPressedThisFrame && !overUi && cam != null)
            {
                int other = CharacterPreview.CandidateAt(cam.ScreenPointToRay(pos), _role);
                if (other >= 0) { Pick(other); _lastMouse = pos; return; }
            }
            if ((mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame) && !overUi) _dragging = true;
            if (!held) _dragging = false;
            if (_dragging) CharacterPreview.Turn(_canPick ? _role : 0, -(pos.x - _lastMouse.x) * 0.45f);
            _lastMouse = pos;
            float wheel = mouse.scroll.ReadValue().y;
            if (!overUi && Mathf.Abs(wheel) > 0.01f) LoginStage.CreateZoom = Mathf.Clamp(LoginStage.CreateZoom + Mathf.Sign(wheel) * 0.12f, -1f, 1f);
        }

        bool _dragging, _refocused;

        void Create()
        {
            string name = _name != null ? _name.text.Trim() : "";
            if (name.Length == 0) { Step(PanelStep); Ui.Panel<MessageBoxPanel>().Info("Please name your character (letters, digits and _, at most 16)."); return; }
            // the pack is remembered for this character and sent to the server (/charmodel) when it enters the world
            Core.ClientConfig.Current.SetCharacterModel(name, Pack?.Id);
            Flow.Create(new CharacterCreation { Name = name, RoleIndex = _role, FaceIndex = _face, Hair = _hair, HairColor = _hairColor, CityIndex = _city });
        }

        public override void Exit()
        {
            LoginStage.CreateZoom = LoginStage.CreateRest;
            VcoUi.Close("charcreate");
        }
    }
}
