using System;
using System.Net;
using UnityEngine;

namespace FiremanDesktop
{
    internal sealed partial class DeskUi
    {
        private string server = PlayerPrefs.GetString("Fireman.Server", "127.0.0.1");
        private string port = PlayerPrefs.GetInt("Fireman.Port", LanLink.DefaultPort).ToString();
        private int selectedWorld = 1, selectedLevel = 1;
        private string localAddress;

        private void DrawLan()
        {
            Fill(new Rect(24, 101, 387, 460), Steel);
            Fill(new Rect(428, 101, 548, 460), Steel);
            Write(46, 119, 343, 42, T("Host address", "Адрес хоста"));
            GUI.enabled = !Round.IsNetwork;
            server = Field(new Rect(46, 163, 342, 44), server, 128);
            Write(46, 220, 343, 42, T("Port", "Порт"));
            port = Field(new Rect(46, 262, 342, 44), port, 5);
            GUI.enabled = true;

            string status = T("Two players on the same network", "Два игрока в одной сети");
            if (Round.IsNetwork)
                status = Round.Connected ? (Round.IsGuest ? T("Guest", "Гость") : T("Host", "Хост")) + "  •  2 / 2" :
                    Round.IsGuest ? T("Connecting…", "Подключение…") : T("Waiting for partner  •  1 / 2", "Ожидание напарника  •  1 / 2");
            Write(46, 323, 343, 56, status);
            if (!Round.IsNetwork)
            {
                bool host = Button(new Rect(46, 406, 166, 49), T("Host", "Создать"), true);
                bool join = Button(new Rect(222, 406, 166, 49), T("Join", "Войти"), false);
                if (host || join)
                {
                    int number;
                    int.TryParse(port, out number);
                    IPAddress parsed;
                    string address = server.Trim();
                    bool validAddress = IPAddress.TryParse(address, out parsed) ||
                        Uri.CheckHostName(address) == UriHostNameType.Dns;
                    if (number < 1 || number > 65535 || (join && !validAddress))
                        Notify(T("Check the host address and port.", "Проверьте адрес хоста и порт."));
                    else
                    {
                        PlayerPrefs.SetString("Fireman.Server", address);
                        PlayerPrefs.SetInt("Fireman.Port", number);
                        PlayerPrefs.Save();
                        if (host)
                        {
                            if (!Round.Host(number)) Notify(T("Cannot listen on that port.", "Не удалось открыть порт."));
                            else localAddress = LanSocket.LocalAddress();
                        }
                        else Round.Join(address, number);
                    }
                }
            }
            else
            {
                if (!Round.IsGuest && !string.IsNullOrEmpty(localAddress))
                    Caption(46, 377, 342, 66, T("Share with your partner", "Адрес для напарника") +
                        "\n" + localAddress + " : " + port);
                if (Button(new Rect(46, 458, 342, 49), T("Disconnect", "Отключиться"), false))
                    Round.Disconnect();
            }

            if (!Round.IsNetwork || Round.IsGuest)
            {
                Write(454, 148, 480, 54, Round.IsGuest && Round.Connected ?
                    T("The host chooses the mission", "Хост выбирает задание") :
                    T("Play together", "Совместное прохождение"));
                Caption(454, 226, 480, 103, Round.IsGuest && Round.Connected ?
                    T("When the host starts, both players load the same mission.",
                      "Когда хост начнёт игру, у обоих загрузится одно задание.") :
                    T("Create a game on one PC. On the second PC, enter the host’s address and the same port, then choose Join.",
                      "Создайте игру на одном ПК. На втором введите адрес хоста и тот же порт, затем нажмите «Войти»."));
                return;
            }

            if (Button(new Rect(448, 125, 48, 39), "‹", false)) selectedWorld = (selectedWorld + 1) % 3 + 1;
            GUI.Label(new Rect(500, 125, 336, 39), T("World ", "Мир ") + selectedWorld + " / 3", toolbar);
            if (Button(new Rect(844, 125, 48, 39), "›", false)) selectedWorld = selectedWorld % 3 + 1;
            int progress = VarsManager.Instance.getProgression();
            for (int i = 0; i < 18; i++)
            {
                GUI.enabled = selectedWorld * 1000 + i + 1 <= progress;
                if (Button(new Rect(452 + (i % 6) * 82, 189 + (i / 6) * 65, 71, 54),
                    (i + 1).ToString(), selectedLevel == i + 1 && GUI.enabled)) selectedLevel = i + 1;
            }
            GUI.enabled = Round.Connected && selectedWorld * 1000 + selectedLevel <= progress;
            if (Button(new Rect(452, 410, 246, 55), T("Start mission", "Начать задание"), true))
                Round.HostStart(selectedWorld, selectedLevel, null);
            GUI.enabled = Round.Connected;
            if (Button(new Rect(713, 410, 231, 55), T("My maps", "Мои карты"), false))
                OpenLibrary(true);
            GUI.enabled = true;
            Caption(454, 480, 490, 52, T("Campaign levels use the host’s unlocks. Custom maps transfer when the mission starts.",
                "Доступ к уровням кампании зависит от прогресса хоста. Своя карта передаётся при старте."));
        }

    }
}
