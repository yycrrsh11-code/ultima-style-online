// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Game.Data;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Assets;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI.Gumps
{
    internal class PopupMenuGump : Gump
    {
        private int _pressedItem = -1;
        private readonly PopupMenuData _data;
        // Context menus already dismiss on outside taps; no X over the first row.
        protected override bool HasExplicitCloseButton => UnityEngine.Application.isMobilePlatform;

        public PopupMenuGump(World world, PopupMenuData data) : base(world, 0, 0)
        {
            CanMove = false;
            CanCloseWithRightClick = true;
            _data = data;

            ResizePic pic = new ResizePic(0x0A3C)
            {
                Alpha = 0.75f
            };

            Add(pic);
            int offsetY = 10;
            bool arrowAdded = false;
            int width = 0, height = 20;

            for (int i = 0; i < data.Items.Length; i++)
            {
                ref PopupMenuItem item = ref data.Items[i];

                string text = UnityEngine.Application.isMobilePlatform && item.Cliloc == 3006130 ? "길들이기" : Client.Game.UO.FileManager.Clilocs.GetString(item.Cliloc);

                ushort hue = item.Hue;

                if (item.ReplacedHue != 0)
                {
                    uint h = (HuesHelper.Color16To32(item.ReplacedHue) << 8) | 0xFF;

                    Client.Game.UO.FileManager.Fonts.SetUseHTML(true, h);
                }

                Label label = new Label(text, true, hue, font: 1)
                {
                    X = 10,
                    Y = offsetY
                };

                Client.Game.UO.FileManager.Fonts.SetUseHTML(false);

                int rowHeight = UnityEngine.Application.isMobilePlatform ? Math.Max(36, label.Height + 10) : label.Height;
                if (UnityEngine.Application.isMobilePlatform) label.Y = offsetY + (rowHeight - label.Height) / 2;
                HitBox box = new HitBox(10, offsetY, label.Width, rowHeight)
                {
                    Tag = item.Index
                };

                Add(box);
                Add(label);

                if ((item.Flags & 0x02) != 0 && !arrowAdded)
                {
                    arrowAdded = true;

                    // TODO: wat?
                    Add
                    (
                        new Button(0, 0x15E6, 0x15E2, 0x15E2)
                        {
                            X = 20,
                            Y = offsetY
                        }
                    );

                    height += 20;
                }

                offsetY += rowHeight;
                height += rowHeight;
                width = Math.Max(width, label.Width);
                if (UnityEngine.Application.isMobilePlatform) width = Math.Max(width, 140);
            }

            width += 20;

            if (height <= 10 || width <= 20)
            {
                Dispose();
            }
            else
            {
                pic.Width = width;
                pic.Height = height;

                foreach (HitBox box in FindControls<HitBox>())
                {
                    box.Width = width - 20;
                }
            }
        }

        private int ItemAt(int x, int y)
        {
            foreach (HitBox box in FindControls<HitBox>())
            {
                if (x < box.X || y < box.Y || x >= box.X + box.Width || y >= box.Y + box.Height)
                    continue;
                ushort index = (ushort)box.Tag;
                foreach (PopupMenuItem item in _data.Items)
                    if (item.Index == index && (item.Flags & 0x01) == 0)
                        return index;
            }
            return -1;
        }

        protected override void OnMouseDown(int x, int y, MouseButtonType button)
        {
            if (button == MouseButtonType.Left)
                _pressedItem = ItemAt(x, y);
            base.OnMouseDown(x, y, button);
        }

        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (button != MouseButtonType.Left) return;
            int selected = ItemAt(x, y);
            if (selected >= 0 && selected == _pressedItem)
            {
                GameActions.ResponsePopupMenu(_data.Serial, (ushort)selected);
                Dispose();
            }
            _pressedItem = -1;
        }
    }
}