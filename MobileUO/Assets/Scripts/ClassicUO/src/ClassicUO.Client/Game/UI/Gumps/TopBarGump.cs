// SPDX-License-Identifier: BSD-2-Clause

using System.Collections.Generic;
using System.Linq;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Assets;
using ClassicUO.Renderer;
using ClassicUO.Resources;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI.Gumps
{
    internal class TopBarGump : Gump
    {
        private readonly Dictionary<Buttons, long> _nextServerMenuRequest = new Dictionary<Buttons, long>();
        private readonly List<RighClickableButton> _expandedButtons = new List<RighClickableButton>();
        private ResizePic _expandedBackground;
        private int _lastLayoutWidth = -1;
        private static readonly System.Diagnostics.Stopwatch MenuClock = System.Diagnostics.Stopwatch.StartNew();

        private void ToggleServerMenu(Buttons menu, string command, params string[] titles)
        {
            if (!World.InGame || !ClassicUO.Network.NetClient.Socket.IsConnected) return;
            if (CloseServerMenu(titles))
            {
                _nextServerMenuRequest.Remove(menu);
                return;
            }
            long now = MenuClock.ElapsedMilliseconds;
            if (_nextServerMenuRequest.TryGetValue(menu, out long next) && now < next) return;
            _nextServerMenuRequest[menu] = now + 1200;
            GameActions.Say(command);
        }

        private TopBarGump(World world) : base(world, 0, 0)
        {
            CanMove = true;
            AcceptMouseInput = true;
            CanCloseWithRightClick = false;
            CloseOnDoubleClick = false;

            // little
            Add(new ResizePic(0x13BE) { Width = 30, Height = 27 }, 2);

            Add(
                new Button(0, 0x15A1, 0x15A1, 0x15A1)
                {
                    X = 5,
                    Y = 3,
                    ToPage = 1
                },
                2
            );

            // big
            int smallWidth = 50;
            ref readonly var gumpInfo = ref Client.Game.UO.Gumps.GetGump(0x098B);
            if (gumpInfo.Texture != null)
            {
                smallWidth = gumpInfo.UV.Width;
            }

            int largeWidth = 100;

            gumpInfo = ref Client.Game.UO.Gumps.GetGump(0x098D);
            if (gumpInfo.Texture != null)
            {
                largeWidth = gumpInfo.UV.Width;
            }

            int[][] textTable =
            {
                new[] { 0, (int)Buttons.Map },
                new[] { 1, (int)Buttons.Paperdoll },
                new[] { 1, (int)Buttons.Inventory },
                new[] { 1, (int)Buttons.Journal },
                new[] { 0, (int)Buttons.Chat },
                new[] { 0, (int)Buttons.Help },
                new[] { 1, (int)Buttons.WorldMap },
                new[] { 1, (int)Buttons.Travel },
                new[] { 1, (int)Buttons.AutoHunt },
                new[] { 1, (int)Buttons.AutoTraining },
                new[] { 1, (int)Buttons.QuickSlots }
            };

            var cliloc = Client.Game.UO.FileManager.Clilocs;

            string[] texts =
            {
                cliloc.GetString(3000430, ResGumps.Map),
                cliloc.GetString(3000133, ResGumps.Paperdoll),
                cliloc.GetString(3000431, ResGumps.Inventory),
                cliloc.GetString(3000129, ResGumps.Journal),
                cliloc.GetString(3000131, ResGumps.Chat),
                cliloc.GetString(3000134, ResGumps.Help),
                StringHelper.CapitalizeAllWords(cliloc.GetString(1015233, ResGumps.WorldMap)),
                "마을·던전",
                "자동사냥",
                "자동수련",
                UnityEngine.Application.isMobilePlatform ? "마법등록" : "단축키"
            };

            ResizePic background;

            Add(background = new ResizePic(0x13BE) { Height = 27 }, 1);
            _expandedBackground = background;

            Add(
                new Button(0, 0x15A4, 0x15A4, 0x15A4)
                {
                    X = 5,
                    Y = 3,
                    ToPage = 2
                },
                1
            );

            int startX = 30;

            for (int i = 0; i < textTable.Length; i++)
            {
                ushort graphic = (ushort)(textTable[i][0] != 0 ? 0x098D : 0x098B);

                var menuButton = new RighClickableButton(
                        textTable[i][1],
                        graphic,
                        graphic,
                        graphic,
                        texts[i],
                        1,
                        true,
                        0,
                        0x0036
                    )
                    {
                        ButtonAction = ButtonAction.Activate,
                        X = startX,
                        Y = 1,
                        FontCenter = true
                    };
                Add(menuButton, 1);
                _expandedButtons.Add(menuButton);

                startX += (textTable[i][0] != 0 ? largeWidth : smallWidth) + 1;
                background.Width = startX;
            }

            background.Width = startX + 1;

            //layer
            LayerOrder = UILayer.Over;
            LayoutMobileMenu();
        }

        private void LayoutMobileMenu()
        {
            if (!UnityEngine.Application.isMobilePlatform || _expandedBackground == null) return;
            int available = System.Math.Max(30, Client.Game.Window.ClientBounds.Width);
            if (_lastLayoutWidth == available) return;
            _lastLayoutWidth = available;
            int x = 30, y = 1, widest = 30;
            foreach (RighClickableButton button in _expandedButtons)
            {
                if (x + button.Width + 1 > available && x > 0)
                {
                    x = 0;
                    y += 27;
                }
                button.X = x;
                button.Y = y;
                x += button.Width + 1;
                widest = System.Math.Max(widest, x);
            }
            _expandedBackground.Width = widest + 1;
            _expandedBackground.Height = y + 26;
            WantUpdateSize = true;
        }

        public override void Update()
        {
            if (IsDisposed) return;
            LayoutMobileMenu();
            base.Update();
            if (UnityEngine.Application.isMobilePlatform && !IsDisposed) SetInScreen();
        }

        public bool IsMinimized { get; private set; }

        public static void Create(World world)
        {
            TopBarGump gump = UIManager.GetGump<TopBarGump>();

            if (gump == null)
            {
                if (
                    ProfileManager.CurrentProfile.TopbarGumpPosition.X < 0
                    || ProfileManager.CurrentProfile.TopbarGumpPosition.Y < 0
                )
                {
                    ProfileManager.CurrentProfile.TopbarGumpPosition = Point.Zero;
                }

                UIManager.Add(
                    gump = new TopBarGump(world)
                    {
                        X = ProfileManager.CurrentProfile.TopbarGumpPosition.X,
                        Y = ProfileManager.CurrentProfile.TopbarGumpPosition.Y
                    }
                );

                if (ProfileManager.CurrentProfile.TopbarGumpIsMinimized)
                {
                    gump.ChangePage(2);
                }
            }
            else
            {
                Log.Error(ResGumps.TopBarGumpAlreadyExists);
            }
        }

        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (button == MouseButtonType.Right && (X != 0 || Y != 0))
            {
                X = 0;
                Y = 0;

                if (ProfileManager.CurrentProfile != null)
                    ProfileManager.CurrentProfile.TopbarGumpPosition = Location;
            }
        }

        public override void OnPageChanged()
        {
            IsMinimized = ActivePage == 2;
            if (ProfileManager.CurrentProfile != null)
                ProfileManager.CurrentProfile.TopbarGumpIsMinimized = IsMinimized;
            WantUpdateSize = true;
        }

        protected override void OnDragEnd(int x, int y)
        {
            base.OnDragEnd(x, y);
            if (UnityEngine.Application.isMobilePlatform) SetInScreen();
            if (ProfileManager.CurrentProfile != null)
                ProfileManager.CurrentProfile.TopbarGumpPosition = Location;
        }

        private bool CloseLocalMenu<T>(uint? serial = null) where T : Gump
        {
            T gump = UIManager.GetGump<T>(serial);
            // Explicit menu toggle also closes windows that disable right-click, such as WorldMap.
            if (gump == null) return false;
            gump.Dispose();
            return true;
        }

        private bool CloseServerMenu(params string[] titles)
        {
            // Match only our own known server window titles, not unrelated NPC dialogs.
            Gump[] matches = UIManager.Gumps.Where(g => !g.IsDisposed && g.IsFromServer &&
                g.ServerSerial != 0 && g.CanCloseWithRightClick &&
                g.Children.OfType<Label>().Any(label => titles.Contains(label.Text))).ToArray();
            foreach (Gump gump in matches) gump.OnButtonClick(0);
            return matches.Length != 0;
        }

        public override void OnButtonClick(int buttonID)
        {
            if (IsDisposed || World.Player == null || ProfileManager.CurrentProfile == null) return;
            switch ((Buttons)buttonID)
            {
                case Buttons.Map:
                    if (!CloseLocalMenu<MiniMapGump>()) GameActions.OpenMiniMap(World);

                    break;

                case Buttons.Paperdoll:
                    if (!CloseLocalMenu<PaperDollGump>(World.Player.Serial)) GameActions.OpenPaperdoll(World, World.Player);

                    break;

                case Buttons.Inventory:
                {
                    Item backpack = World.Player?.FindItemByLayer(Layer.Backpack);
                    if (backpack != null && !CloseLocalMenu<ContainerGump>(backpack.Serial))
                        GameActions.OpenBackpack(World);
                    break;
                }

                case Buttons.Journal:
                    if (!CloseLocalMenu<JournalGump>() && !CloseLocalMenu<ResizableJournal>()) GameActions.OpenJournal(World);

                    break;

                case Buttons.Chat:
                    if (!CloseLocalMenu<ChatGump>() && !CloseLocalMenu<ChatGumpChooseName>()) GameActions.OpenChat(World);

                    break;

                case Buttons.Travel:
                    ToggleServerMenu(Buttons.Travel, "[DungeonTravel", "순간이동", "순간이동 확인");
                    break;

                case Buttons.AutoHunt:
                {
                    AutoHuntGump autoHuntGump = UIManager.GetGump<AutoHuntGump>();
                    if (autoHuntGump == null)
                    {
                        UIManager.Add(new AutoHuntGump(World));
                    }
                    else
                    {
                        autoHuntGump.Dispose();
                    }

                    break;
                }

                case Buttons.AutoTraining:
                    ToggleServerMenu(Buttons.AutoTraining, "[AutoTraining", "마을 자동수련");
                    break;

                case Buttons.QuickSlots:
                    if (UnityEngine.Application.isMobilePlatform)
                    {
                        CloseLocalMenu<MobileQuickSlotsGump>();
                        UseSpellButtonGump.ToggleMobileRegistration(World);
                    }
                    else if (!CloseLocalMenu<MobileQuickSlotsGump>()) UIManager.Add(new MobileQuickSlotsGump(World));
                    break;

                case Buttons.Help:
                    GameActions.RequestHelp();

                    break;

                case Buttons.WorldMap:
                    if (!CloseLocalMenu<WorldMapGump>()) GameActions.OpenWorldMap(World);

                    break;
            }
        }

        private enum Buttons
        {
            Map,
            Paperdoll,
            Inventory,
            Journal,
            Chat,
            Help,
            WorldMap,
            Travel,
            AutoHunt,
            AutoTraining,
            QuickSlots
        }

        private class RighClickableButton : Button
        {
            public RighClickableButton(
                int buttonID,
                ushort normal,
                ushort pressed,
                ushort over = 0,
                string caption = "",
                byte font = 0,
                bool isunicode = true,
                ushort normalHue = ushort.MaxValue,
                ushort hoverHue = ushort.MaxValue
            ) : base(buttonID, normal, pressed, over, caption, font, isunicode, normalHue, hoverHue)
            { }

            public RighClickableButton(List<string> parts) : base(parts) { }

            protected override void OnMouseUp(int x, int y, MouseButtonType button)
            {
                if (IsDisposed || !IsEnabled || !IsVisible) return;
                if (button == MouseButtonType.Left && (x < 0 || y < 0 || x >= Width || y >= Height)) return;
                base.OnMouseUp(x, y, button);
                if (button == MouseButtonType.Right)
                    Parent?.InvokeMouseUp(new Point(ScreenCoordinateX + x, ScreenCoordinateY + y), button);
            }
        }
    }
}
