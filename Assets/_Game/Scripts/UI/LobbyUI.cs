using System.Collections.Generic;
using RubberbandRacing.Band;
using RubberbandRacing.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// Session and round screens (UI Toolkit, built in code): host/join menu while offline, the lobby (join code,
    /// players, host controls), a phase banner with the timer, and the vote cards. Placeholder look until M6.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class LobbyUI : MonoBehaviour
    {
        public StyleSheet styleSheet;

        UIDocument _doc;
        VisualElement _root;
        // Menu (offline)
        VisualElement _menu;
        TextField _name, _code, _ip;
        Label _menuStatus;
        // Lobby (in session)
        VisualElement _lobby, _players, _hostControls;
        Label _codeLabel, _lobbyWait;
        Toggle _selfVote;
        Button _laps;
        // Banner
        VisualElement _banner;
        Label _bannerTitle, _bannerSub, _bannerTime;
        Button _leave, _settingsButton;
        SettingsPanel _settings;
        // Vote
        VisualElement _vote, _cards;
        readonly List<(ulong id, VisualElement card, Label count, BandShapeGraphic graphic)> _cardList = new List<(ulong, VisualElement, Label, BandShapeGraphic)>();
        int _cardsRound = -1, _cardsCount = -1;
        float _playersTimer;

        SessionService Session => SessionService.Instance;
        GamePhaseManager Game => GamePhaseManager.Instance;
        bool InGame => Game != null && Game.IsSpawned;

        void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            Build();
        }

        void Build()
        {
            _root = _doc.rootVisualElement;
            _root.Clear();
            if (styleSheet) _root.styleSheets.Add(styleSheet);
            _root.AddToClassList("lobby-root");
            _root.pickingMode = PickingMode.Ignore;
            BandToyUI.RegisterRoot(_root);

            // ── Menu ──
            _menu = Panel("menu");
            _menu.Add(Title("Rubberband Racing"));
            _name = new TextField("Name") { maxLength = 16 };
            _name.RegisterValueChangedCallback(e => Session?.SaveName(e.newValue));
            _menu.Add(_name);
            _menu.Add(Row(Btn("Host online", () => _ = Session?.HostRelay(), "primary")));
            _code = new TextField("Join code") { maxLength = 12 };
            _code.AddToClassList("grow");
            _menu.Add(Row(_code, Btn("Join", () => _ = Session?.JoinRelay(_code.value))));
            var lan = new Label("LAN / same PC");
            lan.AddToClassList("small-heading");
            _menu.Add(lan);
            _ip = new TextField { value = "127.0.0.1" };
            _ip.AddToClassList("grow");
            _menu.Add(Row(Btn("Host LAN", () => Session?.HostDirect()), _ip, Btn("Join LAN", () => Session?.JoinDirect(_ip.value))));
            _menuStatus = new Label();
            _menuStatus.AddToClassList("menu-status");
            _menu.Add(_menuStatus);
            var practice = new Label("Not connected: the floor works as an offline practice toy.");
            practice.AddToClassList("menu-note");
            _menu.Add(practice);
            _root.Add(_menu);

            // ── Lobby ──
            _lobby = Panel("lobby");
            _codeLabel = new Label();
            _codeLabel.AddToClassList("code");
            _lobby.Add(Row(_codeLabel, Btn("Copy", () => GUIUtility.systemCopyBuffer = Session?.JoinCode ?? "")));
            _players = new VisualElement();
            _players.AddToClassList("players");
            _lobby.Add(_players);
            _hostControls = new VisualElement();
            _hostControls.Add(Row(Btn("Start round", () => Game?.ServerStartRound(), "primary"),
                Btn("+ Bot", () => Game?.ServerAddBot()), Btn("− Bot", () => Game?.ServerRemoveBot())));
            _laps = Btn("Laps: 3", () => Game?.ServerCycleLaps());
            _hostControls.Add(Row(_laps));
            _selfVote = new Toggle("Allow voting for your own band");
            _selfVote.RegisterValueChangedCallback(e => Game?.ServerSetAllowSelfVote(e.newValue));
            _hostControls.Add(_selfVote);
            _lobby.Add(_hostControls);
            _lobbyWait = new Label("Waiting for the host to start… warm up with your band meanwhile.");
            _lobbyWait.AddToClassList("menu-note");
            _lobby.Add(_lobbyWait);
            _root.Add(_lobby);

            // ── Banner ──
            _banner = new VisualElement();
            _banner.AddToClassList("banner");
            _banner.pickingMode = PickingMode.Ignore;
            _bannerTitle = new Label();
            _bannerTitle.AddToClassList("banner-title");
            _bannerTime = new Label();
            _bannerTime.AddToClassList("banner-time");
            _bannerSub = new Label();
            _bannerSub.AddToClassList("banner-sub");
            var sticker = new VisualElement { pickingMode = PickingMode.Ignore };
            sticker.AddToClassList("banner-sticker");
            foreach (var l in new[] { _bannerTitle, _bannerTime, _bannerSub }) l.pickingMode = PickingMode.Ignore;
            sticker.Add(_bannerTitle);
            sticker.Add(_bannerTime);
            _banner.Add(sticker);
            _banner.Add(_bannerSub);
            _root.Add(_banner);

            _leave = Btn("Leave", () => Session?.Leave());
            _leave.AddToClassList("leave");
            _root.Add(_leave);

            _settingsButton = Btn("Settings", ToggleSettings);
            _settingsButton.AddToClassList("settings-button");
            _root.Add(_settingsButton);

            // ── Vote ──
            _vote = new VisualElement();
            _vote.AddToClassList("vote");
            _vote.pickingMode = PickingMode.Ignore;
            _cards = new VisualElement();
            _cards.AddToClassList("cards");
            _cards.pickingMode = PickingMode.Ignore;
            _vote.Add(_cards);
            _root.Add(_vote);
        }

        void ToggleSettings()
        {
            if (_settings != null) { _settings.RemoveFromHierarchy(); _settings = null; return; }
            _settings = new SettingsPanel(ToggleSettings);
            _root.Add(_settings);
        }

        // ── Helpers ────────────────────────────────────────────────────────────────────────
        static VisualElement Panel(string cls)
        {
            var p = new VisualElement();
            p.AddToClassList("panel");
            p.AddToClassList(cls);
            return p;
        }

        static Label Title(string text)
        {
            var l = new Label(text);
            l.AddToClassList("panel-title");
            return l;
        }

        static Button Btn(string text, System.Action onClick, string cls = null)
        {
            var b = new Button(onClick) { text = text };
            if (cls != null) b.AddToClassList(cls);
            return b;
        }

        static VisualElement Row(params VisualElement[] children)
        {
            var r = new VisualElement();
            r.AddToClassList("row");
            foreach (var c in children) r.Add(c);
            return r;
        }

        static void Show(VisualElement e, bool v) => e.style.display = v ? DisplayStyle.Flex : DisplayStyle.None;

        // ── Update ─────────────────────────────────────────────────────────────────────────
        void Update()
        {
            if (Session == null) { Show(_menu, false); Show(_lobby, false); Show(_banner, false); Show(_leave, false); Show(_vote, false); return; }

            bool inSession = Session.InSession;
            Show(_menu, !inSession);
            var p = InGame ? Game.Phase.Value : GamePhase.Lobby;
            bool racing = inSession && (p == GamePhase.Transition || p == GamePhase.Racing || p == GamePhase.Results);
            // The race HUD owns the screen during the race; settings stay reachable from the lobby and the menu.
            Show(_leave, inSession && !racing);
            Show(_settingsButton, !racing);
            _settingsButton.EnableInClassList("settings-solo", !inSession);
            if (racing && _settings != null) ToggleSettings();
            if (!inSession)
            {
                if (_name.focusController?.focusedElement != _name && _name.value != Session.PlayerName) _name.SetValueWithoutNotify(Session.PlayerName);
                _menuStatus.text = Session.Status;
                _menu.SetEnabled(!Session.Busy);
                Show(_lobby, false);
                Show(_banner, false);
                Show(_vote, false);
                return;
            }

            var phase = InGame ? Game.Phase.Value : GamePhase.Lobby;
            Show(_lobby, phase == GamePhase.Lobby);
            if (phase == GamePhase.Lobby) UpdateLobby();
            UpdateBanner(phase);
            Show(_vote, phase == GamePhase.Vote && InGame);
            if (phase == GamePhase.Vote && InGame) UpdateVote();
        }

        void UpdateLobby()
        {
            _codeLabel.text = Session.IsDirect ? $"LAN  {Session.JoinCode}" : $"Join code  {Session.JoinCode}";
            Show(_hostControls, Session.IsHost);
            Show(_lobbyWait, !Session.IsHost);
            if (InGame) _selfVote.SetValueWithoutNotify(Game.AllowSelfVote.Value);
            if (InGame) _laps.text = $"Laps: {Game.Laps.Value}";

            _playersTimer -= Time.deltaTime;
            if (_playersTimer > 0f) return;
            _playersTimer = 0.25f;
            _players.Clear();
            foreach (var b in NetworkBand.All)
            {
                var l = new Label((b.IsLocalPlayerBand ? "● " : "  ") + b.DisplayName + (b.IsOwnedByServer && !b.IsBot.Value ? "  (host)" : ""));
                l.AddToClassList("player");
                l.style.color = b.Color;
                _players.Add(l);
            }
        }

        void UpdateBanner(GamePhase phase)
        {
            if (!InGame) { Show(_banner, true); _bannerTitle.text = Session.Status.Length > 0 ? Session.Status : "Connecting…"; _bannerTime.text = ""; Show(_bannerTime, false); _bannerSub.text = ""; return; }
            // The dive and the race have their own HUD.
            Show(_banner, phase != GamePhase.Lobby && phase != GamePhase.Transition && phase != GamePhase.Racing && phase != GamePhase.Results);
            float t = Game.TimeLeft;
            int secs = Mathf.CeilToInt(t);
            _bannerTime.text = Game.PhaseEnd.Value > 0d ? $"{secs / 60}:{secs % 60:00}" : "";
            Show(_bannerTime, Game.PhaseEnd.Value > 0d);
            _bannerTime.EnableInClassList("banner-time-urgent", Game.PhaseEnd.Value > 0d && t <= 5f);
            var winner = GamePhaseManager.FindBand(Game.WinnerBand.Value);
            string winnerName = winner ? winner.DisplayName : "?";
            switch (phase)
            {
                case GamePhase.ThrowTug:
                    _bannerTitle.text = $"Round {Game.Round.Value} · Throw & tug";
                    _bannerSub.text = $"{Game.Candidates.Count}/{NetworkBand.All.Count} bands done";
                    break;
                case GamePhase.Vote:
                    _bannerTitle.text = "Vote for a track";
                    _bannerSub.text = "Click a band (or Reroll). You can change your vote until time runs out.";
                    break;
                case GamePhase.StartPick:
                    bool mine = winner && winner.IsLocalPlayerBand;
                    _bannerTitle.text = mine ? "You won! Pick the start" : $"{winnerName} is picking the start";
                    _bannerSub.text = mine
                        ? "Click a spot on your band to put the start line there · races run clockwise"
                        : "Races run clockwise";
                    break;
            }
        }

        void UpdateVote()
        {
            var votes = Game.Votes;
            if (votes == null) return;
            if (_cardsRound != Game.Round.Value || _cardsCount != Game.Candidates.Count) RebuildCards();

            ulong? mine = votes.MyVote;
            foreach (var (id, card, count, graphic) in _cardList)
            {
                int n = votes.CountFor(id);
                count.text = n == 0 ? "" : n == 1 ? "1 vote" : $"{n} votes";
                card.EnableInClassList("card-mine", mine == id);
                graphic?.MarkDirtyRepaint();
            }
        }

        void RebuildCards()
        {
            _cards.Clear();
            _cardList.Clear();
            _cardsRound = Game.Round.Value;
            _cardsCount = Game.Candidates.Count;
            foreach (var id in Game.Candidates)
            {
                var band = GamePhaseManager.FindBand(id);
                if (band == null || band.Band == null) continue;
                var card = new VisualElement();
                card.AddToClassList("card");
                card.style.rotate = new Rotate(((_cards.childCount % 3) - 1) * 1.6f);
                var g = new BandShapeGraphic { Band = band.Band, LineWidth = 3f };
                g.AddToClassList("card-graphic");
                card.Add(g);
                var name = new Label(band.DisplayName + (band.IsLocalPlayerBand ? " (you)" : ""));
                name.AddToClassList("card-name");
                name.style.color = band.Color;
                card.Add(name);
                var count = new Label();
                count.AddToClassList("card-count");
                card.Add(count);
                bool canVote = Game.Votes.CanVoteFor(id);
                card.SetEnabled(canVote);
                ulong target = id;
                card.RegisterCallback<ClickEvent>(_ => Game?.Votes.CastVote(target));
                _cards.Add(card);
                _cardList.Add((id, card, count, g));
            }

            var reroll = new VisualElement();
            reroll.AddToClassList("card");
            reroll.AddToClassList("card-reroll");
            var icon = new Label("?");
            icon.AddToClassList("reroll-icon");
            reroll.Add(icon);
            var rl = new Label("Reroll");
            rl.AddToClassList("card-name");
            reroll.Add(rl);
            var rc = new Label();
            rc.AddToClassList("card-count");
            reroll.Add(rc);
            reroll.RegisterCallback<ClickEvent>(_ => Game?.Votes.CastVote(VoteManager.Reroll));
            _cards.Add(reroll);
            _cardList.Add((VoteManager.Reroll, reroll, rc, null));
        }
    }
}
