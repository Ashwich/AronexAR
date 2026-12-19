using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>Multiplayer lobby in the design's look ("Multiplayer laser tag lobby"). Logic is in UILobby.cs.</summary>
    public partial class UIManager
    {
        RawImage radarArt;
        GameObject hostCard, sideCards;

        /// <summary>White input box with a 3 px ink border.</summary>
        InputField DField(Transform p, float x, float y, float w, float h, string placeholder, string value)
        {
            var border = DBox(p, x, y, w, h, DInk, false, "FieldBorder");
            var bg = DBox(border.transform, 3, 3, w - 6, h - 6, Color.white, true, "Field");
            var t = DText(bg.transform, "", 13, 0, w - 32, h - 6, 22, DInk, DF.SansBold, TextAnchor.MiddleLeft);
            var ph = DText(bg.transform, placeholder, 13, 0, w - 32, h - 6, 22, Hex("6B7A84"), DF.SansBold, TextAnchor.MiddleLeft);
            var f = bg.gameObject.AddComponent<InputField>();
            f.textComponent = t;
            f.placeholder = ph;
            f.targetGraphic = bg;
            f.text = value;
            return f;
        }

        void BuildLobby()
        {
            lobby = MakeScreen("Lobby");
            var f = DFrame(lobby, DStage);
            DHeader(f, "Multiplayer Laser Tag", () =>
            {
                NetGame.I.Leave();
                NetGame.I.StopBrowsing();
                GameManager.I.GoToMenu();
            });
            DText(f, "Your name", 860, 18, 130, 52, 18, DInk, DF.SansBold, TextAnchor.MiddleRight);
            nameField = DField(f, 1002, 18, 230, 52, "Your name", "");
            nameField.characterLimit = 14;
            nameField.onEndEdit.AddListener(v => NetGame.I.SaveName(v));

            // ---- Host a game ----
            var host = DBox(f, 48, 92, 400, 451, DPink, true, "Host");
            hostCard = host.gameObject;
            DArt(host.transform, "host_art", 0, 0, 400, 451);
            DText(host.transform, "Host a game", 26, 20, 360, 64, 68, Color.white, DF.Cond);
            DText(host.transform, "Friends will see your name and tap Join", 26, 92, 360, 26, 19, Color.white, DF.SansBold);
            var hb = DBox(host.transform, 26, 369, 348, 62, Color.white);
            DText(hb.transform, "Host", 0, 0, 348, 62, 36, DInk, DF.Cond, TextAnchor.MiddleCenter);
            DClick(host, () =>
            {
                NetGame.I.SaveName(nameField.text);
                NetGame.I.Host();
            });

            // ---- Games nearby ----
            var nearby = DBox(f, 472, 92, 380, 451, DInk, false, "Browse");
            browsePanel = nearby.gameObject;
            DText(nearby.transform, "Games nearby", 24, 22, 330, 40, 34, Color.white, DF.Cond);
            radarArt = DArt(nearby.transform, "radar", 115, 126, 150, 150);
            radarArt.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            radarArt.rectTransform.anchoredPosition = new Vector2(190f, -201f);
            roomList = DRect(nearby.transform, "Rooms", 20, 74, 340, 360);
            emptyRooms = DText(nearby.transform, "Searching...\n<size=19><color=#FFFFFF>Ask a friend to tap Host a game.</color></size>", 0, 300, 380, 90, 34, Color.white, DF.Cond, TextAnchor.UpperCenter);
            emptyRooms.lineSpacing = 1.1f;

            // ---- Can't see the game? / hotspot ----
            sideCards = DRect(f, "Side", 876, 92, 356, 451).gameObject;
            var code = DBox(sideCards.transform, 0, 0, 356, 214, DCard);
            DText(code.transform, "Can't see the game?", 22, 20, 320, 40, 34, DInk, DF.Cond);
            DText(code.transform, "Type the host's room code", 22, 84, 320, 24, 18, DInk, DF.SansBold);
            ipField = DField(code.transform, 22, 132, 202, 60, "e.g. K7QD", PlayerPrefs.GetString("aronex_lastcode", ""));
            ipField.characterLimit = 15;
            ipField.contentType = InputField.ContentType.Alphanumeric;
            DBtn(code.transform, "Join", 234, 132, 100, 60, DGold, DInk, 32, () =>
            {
                NetGame.I.SaveName(nameField.text);
                if (NetGame.I.JoinIP(ipField.text)) PlayerPrefs.SetString("aronex_lastcode", ipField.text.Trim());
            });
            var hot = DBox(sideCards.transform, 0, 236, 356, 215, DCard);
            DText(hot.transform, "No Wi-Fi? Use a hotspot", 22, 20, 320, 40, 34, DInk, DF.Cond);
            DBtn(hot.transform, "Turn on my hotspot", 22, 69, 312, 56, DInk, Color.white, 28, () =>
            {
                OpenNetworkSettings(true);
                NetGame.I.Status = "Turn on your hotspot (Settings > Personal Hotspot on iPhone, Hotspot & tethering on Android), come back and tap Host. Friends connect to it, then open Multiplayer.";
            });
            DBtn(hot.transform, "Join a friend's hotspot", 22, 137, 312, 56, DCard, DInk, 28, () =>
            {
                OpenNetworkSettings(false);
                NetGame.I.Status = "In Settings > Wi-Fi, connect to your friend's hotspot, then come back here. Their game appears under Games nearby.";
            }, DInk);

            lobbyStatus = DText(f, "", 48, 549, 1000, 40, 16, DInk, DF.SansBold, TextAnchor.UpperLeft);
            lobbyIP = DText(f, "", 1032, 549, 200, 24, 18, DPink, DF.SansBold, TextAnchor.UpperRight);

            // ---- In a room ----
            var sess = DRect(f, "Session", 48, 92, 1184, 451);
            sessionPanel = sess.gameObject;
            var list = DBox(sess, 0, 0, 640, 451, DInk);
            sessionTitle = DText(list.transform, "", 24, 20, 600, 44, 38, Color.white, DF.Cond);
            playersText = DText(list.transform, "", 24, 78, 600, 360, 26, Color.white, DF.SansBold);
            playersText.lineSpacing = 1.25f;
            float cx = 664, cw = 520;
            hostControls = DRect(sess, "HostControls", 0, 0, 1184, 451).gameObject;
            modeBtn = DBtn(hostControls.transform, "Mode: free for all", cx, 0, 254, 72, DCard, DInk, 28, () => NetGame.I.HostSetTeams(!NetGame.I.Teams));
            killsBtn = DBtn(hostControls.transform, "Kills to win: 15", cx + 266, 0, 254, 72, DCard, DInk, 28, () => NetGame.I.HostCycleKillLimit());
            balanceBtn = DBtn(hostControls.transform, "Balance teams", cx + 266, 84, 254, 72, DCard, DInk, 28, () => NetGame.I.HostBalance());
            // kill target: tap the button for 10/20/30/40/50/75/100, or step it by 5
            DBtn(hostControls.transform, "Kills  -5", cx, 168, 254, 72, DCard, DInk, 28, () => NetGame.I.HostStepKillLimit(-5));
            DBtn(hostControls.transform, "Kills  +5", cx + 266, 168, 254, 72, DCard, DInk, 28, () => NetGame.I.HostStepKillLimit(5));
            startBtn = DBtn(hostControls.transform, "Start match", cx, 297, cw, 72, DGold, DInk, 36, () => NetGame.I.HostStartSetup());
            teamBtn = DBtn(sess, "Switch team", cx, 84, 254, 72, DCyan, DInk, 28, () => NetGame.I.SwitchTeam());
            waitText = DText(sess, "Waiting for the host to start...", cx, 297, cw, 72, 28, DInk, DF.Cond, TextAnchor.MiddleCenter);
            leaveRoomBtn = DBtn(sess, "Leave room", cx, 381, cw, 70, DStage, DInk, 30, () =>
            {
                NetGame.I.Leave();
                NetGame.I.StartBrowsing();
            }, DInk);
        }

        /// <summary>One game in "Games nearby": host name, player count and Join.</summary>
        void RoomRow(int i, NetGame.Room room)
        {
            var row = DBox(roomList, 0, i * 88, 340, 80, Hex("22323D"));
            DText(row.transform, room.name + "'s game", 16, 8, 210, 34, 30, Color.white, DF.Cond, TextAnchor.MiddleLeft);
            DText(row.transform, room.count + " player" + (room.count == 1 ? "" : "s") + (room.open ? ", waiting" : ", in a match"), 16, 44, 210, 24, 17, Hex("B4C1C5"), DF.Sans, TextAnchor.MiddleLeft);
            var ep = room.ep;
            var b = DBtn(row.transform, "Join", 236, 12, 92, 56, DGold, DInk, 30, () =>
            {
                NetGame.I.SaveName(nameField.text);
                NetGame.I.Join(ep);
            });
            b.interactable = room.open;
        }
    }
}
