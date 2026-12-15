// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Input;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI.Gumps
{
    internal class Gump : Control
    {
        // MobileUO: added variables
        private Button closeButton;
        public static bool CloseButtonsEnabled;
        private const int DoubleClickCloseHeaderHeight = 32;
        private const int MobileVirtueToggle = -32001;
        private Control[] _mobileVirtueControls;
        private ResizePic _mobileVirtueHeader;
        private NiceButton _mobileVirtueToggle;
        private bool _mobileVirtueCollapsed;
        private int _mobileVirtueExpandedWidth;
        private int _mobileVirtueExpandedHeight;

        // Mobile single-finger double taps are routed through OnMouseDoubleClick.
        public bool CloseOnDoubleClick { get; set; } = true;

        public Gump(World world, uint local, uint server)
        {
            World = world;
            LocalSerial = local;
            ServerSerial = server;
            AcceptMouseInput = false;
            AcceptKeyboardInput = false;
        }

        // MobileUO: NOTE: Make sure close button is always on top
        // MobileUO: added function
        protected override void OnChildAdded()
        {
            UpdateCloseButton();
        }

        // MobileUO: added function
        protected virtual bool HasExplicitCloseButton => false;

        private bool ShowMobileCloseButton => !HasExplicitCloseButton && CanCloseWithRightClick && (CloseButtonsEnabled ||
            (UnityEngine.Application.isMobilePlatform && Client.Game?.Scene is ClassicUO.Game.Scenes.GameScene));

        private void InitCloseButton()
        {
            if ((closeButton == null || closeButton.IsDisposed) && ShowMobileCloseButton)
            {
                closeButton = new Button(MOBILE_CLOSE_BUTTON_ID, 1150, 1152, 1151);
                closeButton.Width = (int) Math.Round(closeButton.Width * 1.25f);
                closeButton.Height = (int) Math.Round(closeButton.Height * 1.5f);
                closeButton.ContainsByBounds = true;
                closeButton.ButtonAction = ButtonAction.Activate;
            }
        }

        // MobileUO: added function
        public void UpdateCloseButton()
        {
            InitCloseButton();
            if (closeButton != null)
            {
                closeButton.IsEnabled = ShowMobileCloseButton;
                closeButton.IsVisible = closeButton.IsEnabled;
                //Force insert closeButton, might be needed if it was somehow removed from Children in the meanwhile
                if (closeButton.Parent != this || (Children.Count > 0 && Children[Children.Count - 1] != closeButton))
                {
                    closeButton.Parent = this;
                }
                closeButton.X = Math.Max(0, Width - closeButton.Width - 3);
                closeButton.Y = 3;
            }
        }

        // Only the original eight-icon Virtue wheel is adapted. Keep all server
        // serials, page numbers, virtue graphic IDs, tooltips and reply buttons.
        internal void ConfigureMobileVirtueMenu()
        {
            if (!UnityEngine.Application.isMobilePlatform || !IsFromServer || IsDisposed) return;
            var originals = Children.Where(c => !c.IsDisposed && !c.IsMobileCloseButton() &&
                c != _mobileVirtueToggle && c != _mobileVirtueHeader).ToArray();
            if (originals.OfType<VirtueGumpPic>().Count() != 8 ||
                !originals.OfType<GumpPic>().Any(pic => pic.Graphic == 104) ||
                originals.Any(c => !(c is GumpPic) && !(c is Button)))
            {
                if (_mobileVirtueControls != null)
                {
                    _mobileVirtueToggle?.Dispose();
                    _mobileVirtueHeader?.Dispose();
                    _mobileVirtueToggle = null;
                    _mobileVirtueHeader = null;
                    _mobileVirtueControls = null;
                    CloseOnDoubleClick = true;
                    WantUpdateSize = true;
                }
                return;
            }

            // Re-parsing a server gump replaces its controls; do not rescale the
            // same instance twice. A fresh request starts in the folded state.
            if (_mobileVirtueControls != null && originals.SequenceEqual(_mobileVirtueControls)) return;
            _mobileVirtueHeader?.Dispose();
            _mobileVirtueToggle?.Dispose();
            _mobileVirtueControls = originals;

            int minX = originals.Min(c => c.X);
            int minY = originals.Min(c => c.Y);
            const float scale = 0.65f;
            foreach (Control c in originals)
            {
                c.X = 8 + (int)Math.Round((c.X - minX) * scale);
                c.Y = 38 + (int)Math.Round((c.Y - minY) * scale);
                c.Width = Math.Max(1, (int)Math.Round(c.Width * scale));
                c.Height = Math.Max(1, (int)Math.Round(c.Height * scale));
                c.WantUpdateSize = false;
                if (c is GumpPic pic) pic.ContainsByBounds = true;
                if (c is Button button) button.ContainsByBounds = true;
            }

            _mobileVirtueExpandedWidth = Math.Max(124, originals.Max(c => c.Bounds.Right) + 8);
            _mobileVirtueExpandedHeight = originals.Max(c => c.Bounds.Bottom) + 8;
            CloseOnDoubleClick = false;
            AcceptMouseInput = true;
            _mobileVirtueHeader = new ResizePic(0x13BE)
                { Width = 124, Height = 34, AcceptMouseInput = false };
            Add(_mobileVirtueHeader);
            _mobileVirtueToggle = new NiceButton(5, 3, 88, 28, ButtonAction.Activate,
                "미덕 펼치기", hue: 0x0481, font: 1)
                { ButtonParameter = MobileVirtueToggle, IsSelectable = false, RequireReleaseInside = true };
            Add(_mobileVirtueToggle);
            _mobileVirtueCollapsed = true;
            // ServUO sends this window at (0, 0), which overlaps the mobile top bar.
            var topBar = UIManager.GetGump<TopBarGump>();
            if (topBar != null && Y < topBar.Y + topBar.Height + 4 && X < topBar.X + topBar.Width)
                Y = topBar.Y + topBar.Height + 4;
            ApplyMobileVirtueLayout();
        }

        private void ApplyMobileVirtueLayout()
        {
            if (_mobileVirtueControls == null || _mobileVirtueToggle == null || _mobileVirtueToggle.IsDisposed
                || _mobileVirtueHeader == null || _mobileVirtueHeader.IsDisposed) return;
            foreach (Control c in _mobileVirtueControls)
            {
                if (!c.IsDisposed) c.IsVisible = !_mobileVirtueCollapsed;
            }
            Width = _mobileVirtueCollapsed ? 124 : _mobileVirtueExpandedWidth;
            Height = _mobileVirtueCollapsed ? 34 : _mobileVirtueExpandedHeight;
            _mobileVirtueHeader.Width = Width;
            _mobileVirtueToggle.TextLabel.Text = _mobileVirtueCollapsed ? "미덕 펼치기" : "미덕 접기";
            WantUpdateSize = false;
            UpdateCloseButton();
            KeepMobileVirtueAccessible();
        }

        private void KeepMobileVirtueAccessible()
        {
            if (_mobileVirtueControls == null || IsDisposed || !UnityEngine.Application.isMobilePlatform) return;
            SetInScreen();
            var topBar = UIManager.GetGump<TopBarGump>();
            if (topBar == null || topBar.IsDisposed || !topBar.IsVisible || !Bounds.Intersects(topBar.Bounds)) return;
            Rectangle viewport = Client.Game.Window.ClientBounds;
            int below = topBar.Y + topBar.Height + 4;
            int above = topBar.Y - Height - 4;
            int right = topBar.X + topBar.Width + 4;
            int left = topBar.X - Width - 4;
            if (below + Height <= viewport.Height) Y = below;
            else if (above >= 0) Y = above;
            else if (right + Width <= viewport.Width) X = right;
            else if (left >= 0) X = left;
            else if (!_mobileVirtueCollapsed && below + 34 <= viewport.Height)
            {
                // After a rotation, retain a reachable folded toggle rather than
                // leave the expanded server menu hidden behind the top bar.
                _mobileVirtueCollapsed = true;
                ApplyMobileVirtueLayout();
            }
        }

        public World World { get; }

        public bool CanBeSaved => GumpType != Gumps.GumpType.None;

        protected bool TryCloseWithDoubleClick(int x, int y, MouseButtonType button)
        {
            if (!CloseOnDoubleClick
                || button != MouseButtonType.Left
                || x < 0 || x >= Width
                || y < 0 || y >= DoubleClickCloseHeaderHeight)
            {
                return false;
            }

            Control hovered = UIManager.MouseOverControl;
            if (hovered != null && hovered != this && hovered.RootParent == this
                && (hovered is Button
                    || hovered is ItemGump
                    || hovered is StbTextBox
                    || hovered is Checkbox
                    || hovered is RadioButton
                    || hovered is ScrollBarBase
                    || hovered is HSliderBar
                    || hovered is HitBox
                    || hovered is PaperDollInteractable
                    || hovered is HtmlControl
                    || hovered is Combobox
                    || hovered is ContextMenuControl))
            {
                return false;
            }

            if (ServerSerial != 0)
            {
                if (!CanCloseWithRightClick)
                {
                    return false;
                }

                CloseWithRightClick();
            }
            else
            {
                Dispose();
            }

            return true;
        }

        public virtual GumpType GumpType { get; }

        public bool InvalidateContents { get; set; }

        public uint MasterGumpSerial { get; set; }


        public override void Update()
        {
            if (InvalidateContents)
            {
                UpdateContents();
                InvalidateContents = false;
            }

            if (ActivePage == 0)
            {
                ActivePage = 1;
            }

            base.Update();
            if (!IsDisposed)
            {
                UpdateCloseButton();
                if (_mobileVirtueControls != null && !UIManager.IsDragging) KeepMobileVirtueAccessible();
            }
        }

        public override void Dispose()
        {
            Item it = World.Items.Get(LocalSerial);

            if (it != null && it.Opened)
            {
                it.Opened = false;
            }

            base.Dispose();

            // MobileUO: added dispose
            if (closeButton != null && closeButton.IsDisposed == false)
            {
                closeButton.Dispose();
                closeButton = null;
            }
        }


        public virtual void Save(XmlTextWriter writer)
        {
            writer.WriteAttributeString("type", ((int) GumpType).ToString());
            writer.WriteAttributeString("x", X.ToString());
            writer.WriteAttributeString("y", Y.ToString());
            writer.WriteAttributeString("serial", LocalSerial.ToString());
        }

        public void SetInScreen()
        {
            Rectangle windowBounds = Client.Game.Window.ClientBounds;

            if (UnityEngine.Application.isMobilePlatform)
            {
                X = Math.Max(0, Math.Min(X, Math.Max(0, windowBounds.Width - Width)));
                Y = Math.Max(0, Math.Min(Y, Math.Max(0, windowBounds.Height - Height)));
                return;
            }

            Rectangle bounds = Bounds;
            bounds.X += windowBounds.X;
            bounds.Y += windowBounds.Y;

            if (windowBounds.Intersects(bounds))
            {
                return;
            }

            X = 0;
            Y = 0;
        }

        public virtual void Restore(XmlElement xml)
        {
        }

        public void RequestUpdateContents()
        {
            InvalidateContents = true;
        }

        protected virtual void UpdateContents()
        {
        }

        protected override void OnDragEnd(int x, int y)
        {
            Point position = Location;
            int halfWidth = Width - (Width >> 2);
            int halfHeight = Height - (Height >> 2);

            if (X < -halfWidth)
            {
                position.X = -halfWidth;
            }

            if (Y < -halfHeight)
            {
                position.Y = -halfHeight;
            }

            if (X > Client.Game.Window.ClientBounds.Width - (Width - halfWidth))
            {
                position.X = Client.Game.Window.ClientBounds.Width - (Width - halfWidth);
            }

            if (Y > Client.Game.Window.ClientBounds.Height - (Height - halfHeight))
            {
                position.Y = Client.Game.Window.ClientBounds.Height - (Height - halfHeight);
            }

            Location = position;
            KeepMobileVirtueAccessible();
        }

        public override bool Draw(UltimaBatcher2D batcher, int x, int y)
        {
            return IsVisible && base.Draw(batcher, x, y);
        }

        public override void OnButtonClick(int buttonID)
        {
            if (buttonID == MobileVirtueToggle && _mobileVirtueControls != null
                && _mobileVirtueToggle != null && !_mobileVirtueToggle.IsDisposed && !IsDisposed)
            {
                _mobileVirtueCollapsed = !_mobileVirtueCollapsed;
                ApplyMobileVirtueLayout();
                return;
            }
            if (!IsDisposed && LocalSerial != 0)
            {
                List<uint> switches = new List<uint>();
                List<Tuple<ushort, string>> entries = new List<Tuple<ushort, string>>();

                foreach (Control control in Children)
                {
                    switch (control)
                    {
                        case Checkbox checkbox when checkbox.IsChecked:
                            switches.Add(control.LocalSerial);

                            break;

                        case StbTextBox textBox:
                            entries.Add(new Tuple<ushort, string>((ushort) textBox.LocalSerial, textBox.Text));

                            break;
                    }
                }

                GameActions.ReplyGump
                (
                    LocalSerial,
                    // Seems like MasterGump serial does not work as expected.
                    /*MasterGumpSerial != 0 ? MasterGumpSerial :*/ ServerSerial,
                    buttonID,
                    switches.ToArray(),
                    entries.ToArray()
                );

                if (CanMove)
                {
                    UIManager.SavePosition(ServerSerial, Location);
                }
                else
                {
                    UIManager.RemovePosition(ServerSerial);
                }

                Dispose();
            }
        }

        protected override bool OnMouseDoubleClick(int x, int y, MouseButtonType button)
        {
            if (TryCloseWithDoubleClick(x, y, button))
            {
                return true;
            }

            return base.OnMouseDoubleClick(x, y, button);
        }

        protected override void CloseWithRightClick()
        {
            if (!CanCloseWithRightClick)
            {
                return;
            }

            if (ServerSerial != 0)
            {
                OnButtonClick(0);
            }

            base.CloseWithRightClick();
        }

        public override void ChangePage(int pageIndex)
        {
            // For a gump, Page is the page that is drawing.
            ActivePage = pageIndex;
        }
    }
}
