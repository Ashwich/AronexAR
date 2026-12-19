using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>Multiplayer screens: lobby (host / find / join by IP), shared start point setup, and match results.</summary>
    public partial class UIManager
    {
        Button leaveRoomBtn;
        GameObject browsePanel, sessionPanel, hostControls;
        InputField nameField, ipField;
        Text lobbyStatus, lobbyIP, emptyRooms, sessionTitle, playersText, waitText;
        RectTransform roomList;
        Button modeBtn, killsBtn, startBtn, teamBtn, balanceBtn;
        float roomsRefresh;
        int roomsShown = -1;

        Text calibStatus, calibPlayers, calibSteps;
        Button setPointBtn, beginBtn;

        Text resTitle, resBoard, resReward, resWait;
        GameObject resHost;

        // ---------------- lobby ----------------

        void BuildLobby()
        {
            lobby = MakeScreen("Lobby");
            Dim(lobby, 0.85f);
            var title = Txt(lobby.transform, "MULTIPLAYER", 76, Palette.Magenta);
            Place(title.rectTransform, new Vector2(0.27f, 1f), new Vector2(0f, -70f), new Vector2(900f, 100f));
            Glow(title, Palette.Cyan, 4f);

            var left = Img(lobby.transform, "Left", Palette.Panel);
            Place(left.rectTransform, new Vector2(0.27f, 0.5f), new Vector2(0f, -40f), new Vector2(860f, 780f));
            var nl = Txt(left.transform, "YOUR NAME", 26, new Color(1f, 1f, 1f, 0.7f), TextAnchor.MiddleLeft);
            Place(nl.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -50f), new Vector2(400f, 40f), new Vector2(0f, 0.5f));
            nameField = Field(left.transform, "Enter your name", new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(780f, 80f), "");
            nameField.characterLimit = 14;
            nameField.onEndEdit.AddListener(v => NetGame.I.SaveName(v));

            Btn(left.transform, "HOST A GAME", "Friends will see your name and tap JOIN", Palette.Lime, new Vector2(0.5f, 1f), new Vector2(0f, -240f), new Vector2(780f, 110f), () =>
            {
                NetGame.I.SaveName(nameField.text);
                NetGame.I.Host();
            }, out _);

            // Two ways to be on the same network.
            var how = Txt(left.transform, "PLAY ON THE SAME WI-FI, OR USE ONE PHONE'S HOTSPOT:", 22, new Color(1f, 1f, 1f, 0.7f), TextAnchor.MiddleLeft);
            Place(how.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -328f), new Vector2(780f, 36f), new Vector2(0f, 0.5f));
            SmallBtn(left.transform, "TURN ON MY HOTSPOT", Palette.Gold, new Vector2(0.5f, 1f), new Vector2(-197f, -392f), new Vector2(386f, 80f), () =>
            {
                OpenNetworkSettings(true);
                NetGame.I.Status = "Turn on your hotspot (Settings > Personal Hotspot on iPhone, Hotspot & tethering on Android), come back and tap HOST A GAME. Friends connect to it, then open MULTIPLAYER.";
            });
            SmallBtn(left.transform, "JOIN A FRIEND'S HOTSPOT", Palette.Cyan, new Vector2(0.5f, 1f), new Vector2(197f, -392f), new Vector2(386f, 80f), () =>
            {
                OpenNetworkSettings(false);
                NetGame.I.Status = "In Settings > Wi-Fi, connect to your friend's hotspot, then come back here. Their game appears on the right.";
            });

            var il = Txt(left.transform, "CAN'T SEE THE GAME?  Type the host's ROOM CODE:", 22, new Color(1f, 1f, 1f, 0.7f), TextAnchor.MiddleLeft);
            Place(il.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -470f), new Vector2(780f, 36f), new Vector2(0f, 0.5f));
            ipField = Field(left.transform, "e.g. K7QD", new Vector2(0.5f, 1f), new Vector2(-130f, -528f), new Vector2(520f, 76f), PlayerPrefs.GetString("aronex_lastcode", ""));
            ipField.characterLimit = 15;
            ipField.contentType = InputField.ContentType.Alphanumeric;
            SmallBtn(left.transform, "JOIN", Palette.Cyan, new Vector2(0.5f, 1f), new Vector2(275f, -528f), new Vector2(230f, 76f), () =>
            {
                NetGame.I.SaveName(nameField.text);
                if (NetGame.I.JoinIP(ipField.text)) PlayerPrefs.SetString("aronex_lastcode", ipField.text.Trim());
            });
            lobbyIP = Txt(left.transform, "", 22, Palette.Gold, TextAnchor.MiddleLeft, FontStyle.Normal);
            Place(lobbyIP.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -596f), new Vector2(780f, 36f), new Vector2(0f, 0.5f));
            lobbyStatus = Txt(left.transform, "", 23, Palette.Cyan, TextAnchor.UpperLeft, FontStyle.Normal);
            Place(lobbyStatus.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -630f), new Vector2(780f, 130f), new Vector2(0f, 1f));

            // Right: nearby rooms OR the current session.
            browsePanel = Img(lobby.transform, "Browse", Palette.Panel).gameObject;
            Place((RectTransform)browsePanel.transform, new Vector2(0.74f, 0.5f), new Vector2(0f, -40f), new Vector2(860f, 780f));
            var bt = Txt(browsePanel.transform, "GAMES NEARBY", 40, Color.white);
            Place(bt.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(800f, 60f));
            roomList = NewRect("Rooms", browsePanel.transform);
            Place(roomList, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(800f, 640f), new Vector2(0.5f, 1f));
            emptyRooms = Txt(browsePanel.transform, "Searching...\nAsk a friend to tap HOST A GAME.", 28, new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleCenter, FontStyle.Normal);
            Place(emptyRooms.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 200f));

            sessionPanel = Img(lobby.transform, "Session", Palette.Panel).gameObject;
            Place((RectTransform)sessionPanel.transform, new Vector2(0.74f, 0.5f), new Vector2(0f, -40f), new Vector2(860f, 780f));
            sessionTitle = Txt(sessionPanel.transform, "", 36, Color.white);
            Place(sessionTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(800f, 60f));
            playersText = Txt(sessionPanel.transform, "", 32, Color.white, TextAnchor.UpperLeft);
            playersText.lineSpacing = 1.25f;
            playersText.fontSize = 28;
            Place(playersText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -105f), new Vector2(760f, 300f), new Vector2(0.5f, 1f));
            teamBtn = SmallBtn(sessionPanel.transform, "SWITCH TEAM", Palette.Cyan, new Vector2(0.5f, 0f), new Vector2(-195f, 320f), new Vector2(370f, 80f),
                () => NetGame.I.SwitchTeam());
            hostControls = NewRect("Host", sessionPanel.transform).gameObject;
            Stretch((RectTransform)hostControls.transform);
            modeBtn = SmallBtn(hostControls.transform, "MODE: FREE FOR ALL", Palette.Magenta, new Vector2(0.5f, 0f), new Vector2(-195f, 220f), new Vector2(370f, 84f),
                () => NetGame.I.HostSetTeams(!NetGame.I.Teams));
            killsBtn = SmallBtn(hostControls.transform, "KILLS TO WIN: 15", Palette.Gold, new Vector2(0.5f, 0f), new Vector2(195f, 220f), new Vector2(370f, 84f),
                () => NetGame.I.HostCycleKillLimit());
            balanceBtn = SmallBtn(hostControls.transform, "BALANCE TEAMS", Palette.Gold, new Vector2(0.5f, 0f), new Vector2(195f, 320f), new Vector2(370f, 80f),
                () => NetGame.I.HostBalance());
            startBtn = SmallBtn(hostControls.transform, "START MATCH", Palette.Lime, new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(760f, 96f),
                () => NetGame.I.HostStartSetup());
            waitText = Txt(sessionPanel.transform, "Waiting for the host to start...", 30, new Color(1f, 1f, 1f, 0.6f));
            Place(waitText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 170f), new Vector2(760f, 60f));

            SmallBtn(lobby.transform, "BACK", new Color(0.7f, 0.7f, 0.75f), new Vector2(0.27f, 0f), new Vector2(-200f, 55f), new Vector2(340f, 84f), () =>
            {
                NetGame.I.Leave();
                NetGame.I.StopBrowsing();
                GameManager.I.GoToMenu();
            });
            leaveRoomBtn = SmallBtn(lobby.transform, "LEAVE ROOM", Palette.Red, new Vector2(0.27f, 0f), new Vector2(200f, 55f), new Vector2(340f, 84f), () =>
            {
                NetGame.I.Leave();
                NetGame.I.StartBrowsing();
            });
        }

        public void ShowLobby()
        {
            ShowOnly(lobby);
            nameField.text = NetGame.I.MyName;
            roomsShown = -1;
            if (!NetGame.I.InSession) NetGame.I.StartBrowsing();
            UpdateLobby();
        }

        void UpdateLobby()
        {
            var ng = NetGame.I;
            bool inS = ng.InSession || (ng.Players.Count == 0 && ng.MyId == 255 && ng.Status.StartsWith("Joining"));
            browsePanel.SetActive(!ng.InSession);
            sessionPanel.SetActive(ng.InSession);
            lobbyStatus.text = ng.Status;
            lobbyIP.text = ng.InSession && ng.IsHost ? "Your room code: " + ng.RoomCode : "";
            if (leaveRoomBtn != null && leaveRoomBtn.gameObject.activeSelf != ng.InSession) leaveRoomBtn.gameObject.SetActive(ng.InSession);

            if (!ng.InSession)
            {
                roomsRefresh -= Time.deltaTime;
                if (roomsRefresh <= 0f || roomsShown != ng.Rooms.Count)
                {
                    roomsRefresh = 0.7f;
                    roomsShown = ng.Rooms.Count;
                    for (int i = roomList.childCount - 1; i >= 0; i--) Destroy(roomList.GetChild(i).gameObject);
                    for (int i = 0; i < ng.Rooms.Count && i < 5; i++)
                    {
                        var room = ng.Rooms[i];
                        var row = Img(roomList, "Room", new Color(1f, 1f, 1f, 0.06f));
                        Place(row.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -i * 124f), new Vector2(800f, 110f), new Vector2(0.5f, 1f));
                        var t = Txt(row.transform, room.name + "'s game\n<size=22><color=#AAAAAA>" + room.count + " player" + (room.count == 1 ? "" : "s") + (room.open ? "  -  waiting" : "  -  IN A MATCH") + "</color></size>",
                            32, Color.white, TextAnchor.MiddleLeft);
                        Place(t.rectTransform, new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(520f, 100f), new Vector2(0f, 0.5f));
                        var ep = room.ep;
                        var b = SmallBtn(row.transform, "JOIN", Palette.Cyan, new Vector2(1f, 0.5f), new Vector2(-120f, 0f), new Vector2(200f, 80f), () =>
                        {
                            NetGame.I.SaveName(nameField.text);
                            NetGame.I.Join(ep);
                        });
                        b.interactable = room.open;
                    }
                    emptyRooms.gameObject.SetActive(ng.Rooms.Count == 0);
                }
                return;
            }

            sessionTitle.text = ng.IsHost ? "YOUR ROOM   <size=26><color=#FFCC33>CODE " + ng.RoomCode + "</color></size>" : "ROOM";
            var sb = new StringBuilder();
            foreach (var p in ng.Players.Values)
            {
                string col = ng.Teams ? (p.team == 0 ? "#00E5FF" : "#FF33BF") : "#FFFFFF";
                if (ng.Teams) sb.Append("<size=20><color=").Append(col).Append(">").Append(p.team == 0 ? "BLUE " : "PINK ").Append("</color></size>");
                sb.Append("<color=").Append(col).Append(">").Append(p.name).Append("</color>");
                if (p.id == 0) sb.Append("  <size=22><color=#FFCC33>HOST</color></size>");
                if (p.id == ng.MyId) sb.Append("  <size=22><color=#AAAAAA>(you)</color></size>");
                sb.Append("  <size=22><color=#888888>").Append(Weapons.Get(p.gun).name).Append("</color></size>\n");
            }
            playersText.text = sb.ToString();
            hostControls.SetActive(ng.IsHost);
            if (teamBtn.gameObject.activeSelf != ng.Teams) teamBtn.gameObject.SetActive(ng.Teams);
            if (balanceBtn.gameObject.activeSelf != ng.Teams) balanceBtn.gameObject.SetActive(ng.Teams);
            if (ng.Teams && ng.Me != null)
                SetLabel(teamBtn, "JOIN " + (ng.Me.team == 0 ? "PINK" : "BLUE") + " TEAM");
            waitText.gameObject.SetActive(!ng.IsHost);
            if (ng.IsHost)
            {
                SetLabel(modeBtn, "MODE: " + (ng.Teams ? "TEAMS" : "FREE FOR ALL"));
                SetLabel(killsBtn, "KILLS TO WIN: " + ng.KillLimit);
                startBtn.interactable = ng.Players.Count >= 2 || Application.isEditor;
                SetLabel(startBtn, ng.Players.Count >= 2 ? "START MATCH" : "WAITING FOR PLAYERS...");
            }
        }

        /// <summary>Opens the phone's hotspot (tethering) or Wi-Fi settings.</summary>
        static void OpenNetworkSettings(bool hotspot)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            string[] actions = hotspot
                ? new[] { "android.settings.TETHER_SETTINGS", "android.settings.WIRELESS_SETTINGS", "android.settings.SETTINGS" }
                : new[] { "android.settings.WIFI_SETTINGS", "android.settings.SETTINGS" };
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            {
                var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                foreach (var a in actions)
                {
                    try
                    {
                        using (var intent = new AndroidJavaObject("android.content.Intent", a))
                        {
                            intent.Call<AndroidJavaObject>("addFlags", 0x10000000);   // FLAG_ACTIVITY_NEW_TASK
                            act.Call("startActivity", intent);
                            return;
                        }
                    }
                    catch (System.Exception) { }
                }
            }
#elif UNITY_IOS && !UNITY_EDITOR
            // iOS doesn't let apps open the hotspot or Wi-Fi pages; the status text says where to go.
#endif
        }

        // ---------------- match countdown ----------------

        Text countNum;

        void BuildCalibrate()
        {
            calib = MakeScreen("Countdown");
            var card = Img(calib.transform, "Card", Palette.Panel);
            // Small card in the top-left corner: the middle of the screen stays clear to aim at the host's phone.
            Place(card.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(620f, 330f), new Vector2(0f, 1f));
            var t = Txt(card.transform, "MATCH STARTING", 36, Palette.Cyan, TextAnchor.MiddleLeft);
            Place(t.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -40f), new Vector2(560f, 50f), new Vector2(0f, 0.5f));
            Glow(t, Palette.Magenta, 3f);
            countNum = Txt(card.transform, "10", 110, Color.white, TextAnchor.MiddleLeft);
            countNum.fontStyle = FontStyle.BoldAndItalic;
            Place(countNum.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -130f), new Vector2(200f, 120f), new Vector2(0f, 0.5f));
            Glow(countNum, Palette.Cyan, 4f);
            calibSteps = Txt(card.transform, "", 24, Color.white, TextAnchor.UpperLeft, FontStyle.Normal);
            calibSteps.lineSpacing = 1.15f;
            Place(calibSteps.rectTransform, new Vector2(0f, 1f), new Vector2(210f, -80f), new Vector2(390f, 150f), new Vector2(0f, 1f));
            calibStatus = Txt(card.transform, "", 23, Palette.Gold, TextAnchor.MiddleLeft);
            Place(calibStatus.rectTransform, new Vector2(0f, 0f), new Vector2(30f, 40f), new Vector2(570f, 50f), new Vector2(0f, 0.5f));

            var side = Img(calib.transform, "Players", Palette.Panel);
            Place(side.rectTransform, new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(420f, 440f), new Vector2(1f, 1f));
            calibPlayers = Txt(side.transform, "", 26, Color.white, TextAnchor.UpperLeft);
            calibPlayers.lineSpacing = 1.2f;
            Stretch(calibPlayers.rectTransform);
            calibPlayers.rectTransform.offsetMin = new Vector2(30f, 20f);
            calibPlayers.rectTransform.offsetMax = new Vector2(-20f, -30f);

            beginBtn = SmallBtn(calib.transform, "CANCEL", Palette.Red, new Vector2(1f, 0f), new Vector2(-250f, 60f), new Vector2(400f, 100f),
                () => NetGame.I.HostCancelCountdown());
            SmallBtn(calib.transform, "LEAVE", new Color(0.7f, 0.7f, 0.75f), new Vector2(0f, 0f), new Vector2(150f, 60f), new Vector2(240f, 80f), () =>
            {
                NetGame.I.Leave();
                GameManager.I.GoToMenu();
            });
        }

        public void ShowCalibrate()
        {
            ShowOnly(calib);
            UpdateCalibrate();
        }

        void UpdateCalibrate()
        {
            var ng = NetGame.I;
            float left = ng.CountdownLeft;
            int n = Mathf.CeilToInt(left);
            string num = n.ToString();
            if (countNum.text != num)
            {
                countNum.text = num;
                if (n > 0 && left > 0.05f) Sfx.Play("beep", 0.5f, n <= 3 ? 1.6f : 1.2f);
            }
            countNum.color = n <= 3 ? Palette.Red : Color.white;
            bool scanning = !ARRig.I.HasFloor && !ARRig.I.Desktop;
            calibSteps.text = ng.IsHost
                ? "Hold your phone up so the others can see your screen. Keep still."
                : "Point your camera at the host's screen (the black and white picture) for 2 seconds.";
            calibStatus.text = scanning ? "Also show the floor for a moment..." : ng.IsHost ? (ng.CanCancel ? "You can still cancel" : "Starting - can't cancel now")
                : ng.Synced ? "SYNCED - you can move anywhere" : "Not synced yet";
            var sb = new StringBuilder("<color=#AAAAAA>PLAYERS</color>\n");
            foreach (var p in ng.Players.Values)
            {
                bool ok = p.id == 0 || p.synced || (p.id == ng.MyId && ng.Synced);
                sb.Append(ok ? "<color=#7CFF8A>OK</color>  " : "<color=#888888>..</color>  ").Append(p.name)
                  .Append(p.id == ng.MyId ? "  <color=#888888>(you)</color>" : "").Append('\n');
            }
            calibPlayers.text = sb.ToString();
            bool showCancel = ng.IsHost;
            if (beginBtn.gameObject.activeSelf != showCancel) beginBtn.gameObject.SetActive(showCancel);
            if (showCancel)
            {
                beginBtn.interactable = ng.CanCancel;
                SetLabel(beginBtn, ng.CanCancel ? "CANCEL" : "STARTING...");
            }
        }

        // ---------------- results ----------------

        void BuildResults()
        {
            results = MakeScreen("Results");
            Dim(results, 0.82f);
            resTitle = Txt(results.transform, "", 96, Palette.Lime);
            Place(resTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(1600f, 130f));
            Glow(resTitle, Palette.Cyan, 4f);
            var card = Img(results.transform, "Board", Palette.Panel);
            Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-330f, 0f), new Vector2(980f, 560f));
            resBoard = Txt(card.transform, "", 34, Color.white, TextAnchor.UpperLeft);
            resBoard.lineSpacing = 1.2f;
            Stretch(resBoard.rectTransform);
            resBoard.rectTransform.offsetMin = new Vector2(40f, 20f);
            resBoard.rectTransform.offsetMax = new Vector2(-40f, -30f);
            resReward = Txt(results.transform, "", 36, Palette.Gold);
            Place(resReward.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(560f, 100f), new Vector2(640f, 300f));
            Glow(resReward, Palette.Orange, 2f);

            resHost = NewRect("HostButtons", results.transform).gameObject;
            Stretch((RectTransform)resHost.transform);
            SmallBtn(resHost.transform, "PLAY AGAIN", Palette.Lime, new Vector2(0.5f, 0f), new Vector2(330f, 100f), new Vector2(420f, 100f), () => NetGame.I.HostStartSetup());
            SmallBtn(resHost.transform, "BACK TO LOBBY", Palette.Cyan, new Vector2(0.5f, 0f), new Vector2(780f, 100f), new Vector2(420f, 100f), () => NetGame.I.HostBackToLobby());
            resWait = Txt(results.transform, "Waiting for the host...", 30, new Color(1f, 1f, 1f, 0.6f));
            Place(resWait.rectTransform, new Vector2(0.5f, 0f), new Vector2(550f, 100f), new Vector2(800f, 60f));
            SmallBtn(results.transform, "LEAVE", new Color(0.7f, 0.7f, 0.75f), new Vector2(0.5f, 0f), new Vector2(-330f, 100f), new Vector2(340f, 100f), () =>
            {
                NetGame.I.Leave();
                GameManager.I.GoToMenu();
            });
        }

        public void ShowMatchResults(bool won, int coins, int prevLevel, int newLevel, System.Collections.Generic.List<GunSkin> unlocked)
        {
            ShowOnly(results);
            resTitle.text = won ? (NetGame.I.Teams ? "YOUR TEAM WINS" : "YOU WIN!") : "MATCH OVER";
            resTitle.color = won ? Palette.Lime : Palette.Red;
            resReward.text = "+" + coins + " COINS\n" + UnlockText(prevLevel, newLevel, unlocked);
            UpdateResults();
        }

        void UpdateResults()
        {
            var ng = NetGame.I;
            var sb = new StringBuilder();
            if (ng.Teams)
                sb.Append("<color=#00E5FF>CYAN ").Append(ng.TeamScore(0)).Append("</color>   vs   <color=#FF33BF>MAGENTA ").Append(ng.TeamScore(1)).Append("</color>\n\n");
            sb.Append("<color=#AAAAAA>#   PLAYER                 KILLS   DEATHS</color>\n");
            int rank = 1;
            foreach (var p in ng.Ranked())
            {
                string col = ng.Teams ? (p.team == 0 ? "#00E5FF" : "#FF33BF") : (p.id == ng.MyId ? "#FFCC33" : "#FFFFFF");
                sb.Append(rank++).Append(".  <color=").Append(col).Append(">").Append(p.name.PadRight(18)).Append("</color>   ")
                  .Append(p.kills.ToString().PadLeft(3)).Append("       ").Append(p.deaths).Append('\n');
            }
            resBoard.text = sb.ToString();
            resHost.SetActive(ng.IsHost);
            resWait.gameObject.SetActive(!ng.IsHost && ng.InSession);
        }
    }
}
