// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Xml;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Assets;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI.Gumps
{
    internal class UseSpellButtonGump : AnchorableGump
    {
        const ushort LOCK_GRAPHIC = 0x1086;

        private GumpPic _background;
        private SpellDefinition _spell;

        private readonly MacroManager _mm;
        private static Profile _registrationProfile;
        private static long _registrationExpiresAt;
        private bool _mobilePressed;
        private bool _mobileDragged;
        private long _mobilePressStarted;
        private static readonly System.Diagnostics.Stopwatch PressClock = System.Diagnostics.Stopwatch.StartNew();
        private const int DeleteHoldMilliseconds = 1000;

        // The standard mobile close button must stay visible so a floating spell shortcut
        // can always be removed without relying on a long-press gesture.
        protected override bool HasExplicitCloseButton => false;

        internal static void ToggleMobileRegistration(World world)
        {
            var profile = ProfileManager.CurrentProfile;
            if (profile == null) return;
            bool cancel = _registrationProfile == profile && PressClock.ElapsedMilliseconds < _registrationExpiresAt;
            _registrationProfile = cancel ? null : profile;
            _registrationExpiresAt = cancel ? 0 : PressClock.ElapsedMilliseconds + 60000;
            GameActions.Print(world, cancel ? "마법 등록 취소" :
                "공격 마법 등록: 주문책에서 아이콘을 끌어낸 뒤 원하는 아이콘을 누르세요. 아이콘을 1초간 길게 누른 뒤 떼면 삭제 확인창이 열립니다.");
        }

        private bool TryRegisterMobileAttack()
        {
            var profile = ProfileManager.CurrentProfile;
            if (profile == null || _registrationProfile != profile) return false;
            if (PressClock.ElapsedMilliseconds >= _registrationExpiresAt)
            {
                _registrationProfile = null;
                return false;
            }
            if (_spell == null || _spell.TargetType != TargetType.Harmful)
            {
                GameActions.Print(World, "공격 마법을 선택하세요. 회복·보조 마법은 아이콘으로 직접 사용합니다.");
                return true;
            }
            int[] slots = MobileQuickSlotsGump.Slots;
            int slot = Array.IndexOf(slots, _spell.ID);
            if (slot < 0) slot = Array.IndexOf(slots, 0);
            // When all legacy slots are occupied, replace only the active attack assignment.
            if (slot < 0 && profile.MobileAttackMode > 0 && profile.MobileAttackMode <= slots.Length)
                slot = profile.MobileAttackMode - 1;
            if (slot < 0)
            {
                GameActions.Print(World, "기존 공격 설정에서 교체할 마법 슬롯을 먼저 선택하세요.");
                return true;
            }
            slots[slot] = _spell.ID;
            profile.MobileAttackMode = slot + 1;
            _registrationProfile = null;
            _registrationExpiresAt = 0;
            MobileQuickSlotsGump.SaveSettings();
            GameActions.Print(World, "공격 마법 등록: " + KoreanGameNames.Spell(_spell.Name));
            return true;
        }

        public bool ShowEdit =>
            Keyboard.Ctrl && Keyboard.Alt && ProfileManager.CurrentProfile.FastSpellsAssign;

        public UseSpellButtonGump(World world) : base(world,0, 0)
        {
            CanMove = true;
            AcceptMouseInput = true;
            CanCloseWithRightClick = true;

            _mm = world.Macros;
        }

        public UseSpellButtonGump(World world, SpellDefinition spell) : this(world)
        {
            _spell = spell;
            BuildGump();
        }

        public override GumpType GumpType => GumpType.SpellButton;

        public int SpellID => _spell?.ID ?? 0;

        public ushort Hue
        {
            set => _background.Hue = value;
        }

        private void BuildGump()
        {
            Add(
                _background = new GumpPic(0, 0, (ushort)_spell.GumpIconSmallID, 0)
                {
                    AcceptMouseInput = false
                }
            );

            int cliloc = GetSpellTooltip(_spell.ID);

            if (cliloc != 0)
            {
                SetTooltip(Client.Game.UO.FileManager.Clilocs.GetString(cliloc), 80);
            }

            WantUpdateSize = true;
            AcceptMouseInput = true;
            GroupMatrixWidth = 44;
            GroupMatrixHeight = 44;
            AnchorType = ANCHOR_TYPE.SPELL;
        }

        public override bool Draw(UltimaBatcher2D batcher, int x, int y)
        {
            base.Draw(batcher, x, y);

            if (ShowEdit)
            {
                Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

                ref readonly var gumpInfo = ref Client.Game.UO.Gumps.GetGump(LOCK_GRAPHIC);

                if (gumpInfo.Texture != null)
                {
                    if (
                        UIManager.MouseOverControl != null
                        && (
                            UIManager.MouseOverControl == this
                            || UIManager.MouseOverControl.RootParent == this
                        )
                    )
                    {
                        hueVector.X = 34;
                        hueVector.Y = 1;
                    }

                    batcher.Draw(
                        gumpInfo.Texture,
                        new Vector2(x + (Width - gumpInfo.UV.Width), y),
                        gumpInfo.UV,
                        hueVector
                    );
                }
            }

            return true;
        }

        private int GetSpellsId()
        {
            var rawSpellId = _spell.ID % 100;
            // Mysticism Spells Id start from 678
            if (rawSpellId > 78)
                return rawSpellId - 78;
            return rawSpellId;
        }

        private static int GetSpellTooltip(int id)
        {
            if (id >= 1 && id <= 64) // Magery
            {
                return 3002011 + (id - 1);
            }

            if (id >= 101 && id <= 117) // necro
            {
                return 1060509 + (id - 101);
            }

            if (id >= 201 && id <= 210)
            {
                return 1060585 + (id - 201);
            }

            if (id >= 401 && id <= 406)
            {
                return 1060595 + (id - 401);
            }

            if (id >= 501 && id <= 508)
            {
                return 1060610 + (id - 501);
            }

            if (id >= 601 && id <= 616)
            {
                return 1071026 + (id - 601);
            }

            if (id >= 678 && id <= 693)
            {
                return 1031678 + (id - 678);
            }

            if (id >= 701 && id <= 745)
            {
                if (id <= 706)
                {
                    return 1115612 + (id - 701);
                }

                if (id <= 745)
                {
                    return 1155896 + (id - 707);
                }
            }

            return 0;
        }

        protected override void OnMouseDown(int x, int y, MouseButtonType button)
        {
            if (UnityEngine.Application.isMobilePlatform && button == MouseButtonType.Left)
            {
                _mobilePressed = true;
                _mobileDragged = false;
                _mobilePressStarted = PressClock.ElapsedMilliseconds;
            }
            base.OnMouseDown(x, y, button);
        }

        protected override void OnDragBegin(int x, int y)
        {
            _mobileDragged = true;
            base.OnDragBegin(x, y);
        }

        protected override void OnDragEnd(int x, int y)
        {
            base.OnDragEnd(x, y);
            if (UnityEngine.Application.isMobilePlatform) SetInScreen();
        }

        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            base.OnMouseUp(x, y, button);
            if (UnityEngine.Application.isMobilePlatform)
            {
                if (button != MouseButtonType.Left) return;
                bool tap = _mobilePressed && !_mobileDragged && x >= 0 && y >= 0 && x < Width && y < Height;
                _mobilePressed = false;
                if (!tap || IsDisposed || _spell == null) return;
                if (PressClock.ElapsedMilliseconds - _mobilePressStarted >= DeleteHoldMilliseconds)
                {
                    if (UIManager.GetGump<MobileSpellDeleteGump>() == null)
                        UIManager.Add(new MobileSpellDeleteGump(World, this));
                    return;
                }
                if (World.Player == null || World.Player.IsDead ||
                    !ClassicUO.Network.NetClient.Socket.IsConnected) return;
                if (TryRegisterMobileAttack()) return;
                if (World.TargetManager.IsTargeting)
                {
                    GameActions.Print(World, "현재 대상 지정을 먼저 완료하세요.");
                    return;
                }
                GameActions.CastSpell(_spell.ID);
                return;
            }

            Point offset = Mouse.LDragOffset;

            if (button == MouseButtonType.Left && ShowEdit)
            {
                Macro mCast = Macro.CreateFastMacro(
                    _spell.Name,
                    MacroType.CastSpell,
                    (MacroSubType)GetSpellsId() + SpellBookDefinition.GetSpellsGroup(_spell.ID)
                );
                if (_mm.FindMacro(_spell.Name) == null)
                {
                    _mm.MoveToBack(mCast);
                }
                GameActions.OpenMacroGump(World, _spell.Name);
            }

            if (
                ProfileManager.CurrentProfile.CastSpellsByOneClick
                && button == MouseButtonType.Left
                && Math.Abs(offset.X) < 5
                && Math.Abs(offset.Y) < 5
            )
            {
                GameActions.CastSpell(_spell.ID);
            }
        }

        protected override bool OnMouseDoubleClick(int x, int y, MouseButtonType button)
        {
            // On mobile the next touch still needs its own down/up pair, even
            // when the global mouse timer classified it as a double-click.
            if (UnityEngine.Application.isMobilePlatform && button == MouseButtonType.Left)
                return false;
            if (
                !ProfileManager.CurrentProfile.CastSpellsByOneClick
                && button == MouseButtonType.Left
            )
            {
                GameActions.CastSpell(_spell.ID);

                return true;
            }

            return false;
        }

        internal void DeleteMobileShortcut()
        {
            if (IsDisposed) return;
            // Removing an icon does not remove learned magic or auto-hunt settings.
            Dispose();
        }

        public override void Save(XmlTextWriter writer)
        {
            base.Save(writer);
            writer.WriteAttributeString("id", _spell.ID.ToString());
        }

        public override void Restore(XmlElement xml)
        {
            base.Restore(xml);
            _spell = SpellDefinition.FullIndexGetSpell(int.Parse(xml.GetAttribute("id")));
            BuildGump();
        }
    }

    internal sealed class MobileSpellDeleteGump : Gump
    {
        private readonly UseSpellButtonGump _icon;
        protected override bool HasExplicitCloseButton => true;

        public MobileSpellDeleteGump(World world, UseSpellButtonGump icon) : base(world, 0, 0)
        {
            _icon = icon;
            CanMove = false;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            CloseOnDoubleClick = false;
            AcceptMouseInput = true;
            IsModal = true;
            LayerOrder = UILayer.Over;
            WantUpdateSize = false;
            Width = 240;
            Height = 105;
            X = (Client.Game.Window.ClientBounds.Width - Width) / 2;
            Y = (Client.Game.Window.ClientBounds.Height - Height) / 2;
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            Add(new Label("마법 아이콘을 삭제할까요?", true, 0x0481, 220, 1) { X = 10, Y = 13 });
            Add(new NiceButton(10, 55, 105, 36, ButtonAction.Activate, "취소", hue: 0x0481, font: 1)
                { ButtonParameter = 1, IsSelectable = false, RequireReleaseInside = true });
            Add(new NiceButton(125, 55, 105, 36, ButtonAction.Activate, "삭제", hue: 0x0481, font: 1)
                { ButtonParameter = 2, IsSelectable = false, RequireReleaseInside = true });
            SetInScreen();
        }

        public override void OnButtonClick(int id)
        {
            if (IsDisposed || (id != 1 && id != 2)) return;
            if (id == 2) _icon.DeleteMobileShortcut();
            Dispose();
        }
    }

}
