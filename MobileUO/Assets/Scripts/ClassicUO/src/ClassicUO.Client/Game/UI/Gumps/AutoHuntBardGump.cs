using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps
{
    internal sealed class AutoHuntBardGump : RememberedAutomationGump
    {
        private const int Discordance = 1;
        private const int Peacemaking = 2;
        private const int Provocation = 3;
        private const int Mastery = 4;
        private const int AreaPeace = 5;
        private const int CycleMastery = 6;
        private const int PrimaryInstrument = 7;
        private const int BackupInstrument = 8;
        private const int SlayerInstruments = 9;
        private const int PlayerHealthDown = 10;
        private const int PlayerHealthUp = 11;
        private const int PetHealthDown = 12;
        private const int PetHealthUp = 13;
        private const int ThreatDown = 14;
        private const int ThreatUp = 15;
        private const int PriorityButtonId = 20;

        private readonly Label _summary;
        private readonly Profile _ownerProfile;

        public AutoHuntBardGump(World world) : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            Width = 360;
            Height = 510;
            X = 24;
            Y = 45;

            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            Add(new Label("바드·마스터리 설정", true, 0x0481, 330, 1) { X = 14, Y = 10 });
            AddButton("불협화음", 12, 42, 158, 28, Discordance);
            AddButton("진정", 178, 42, 160, 28, Peacemaking);
            AddButton("도발", 12, 75, 158, 28, Provocation);
            AddButton("마스터리 사용", 178, 75, 160, 28, Mastery);
            AddButton("광역 진정", 12, 108, 158, 28, AreaPeace);
            AddButton("마스터리 선택", 178, 108, 160, 28, CycleMastery);
            AddButton("기본 악기 선택", 12, 141, 158, 28, PrimaryInstrument);
            AddButton("예비 악기 선택", 178, 141, 160, 28, BackupInstrument);

            _summary = Add(new Label(string.Empty, true, 0x0481, 330, 1) { X = 14, Y = 178 });
            AddButton("몬스터별 슬레이어 악기", 12, 260, 326, 28, SlayerInstruments);
            AddButton("본체 진정 기준 −", 12, 294, 158, 28, PlayerHealthDown);
            AddButton("본체 진정 기준 +", 178, 294, 160, 28, PlayerHealthUp);
            AddButton("펫 진정 기준 −", 12, 327, 158, 28, PetHealthDown);
            AddButton("펫 진정 기준 +", 178, 327, 160, 28, PetHealthUp);
            AddButton("위협 수 −", 12, 360, 158, 28, ThreatDown);
            AddButton("위협 수 +", 178, 360, 160, 28, ThreatUp);
            AddButton("행동 우선순위 편집", 12, 406, 326, 30, PriorityButtonId);
            UpdateSummary();
            RestoreWindowPosition();
        }

        public override void OnButtonClick(int buttonID)
        {
            if (IsDisposed || _ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            switch (buttonID)
            {
                case Discordance: settings.UseDiscordance = !settings.UseDiscordance; break;
                case Peacemaking: settings.UsePeacemaking = !settings.UsePeacemaking; break;
                case Provocation: settings.UseProvocation = !settings.UseProvocation; break;
                case Mastery: settings.UseMastery = !settings.UseMastery; break;
                case AreaPeace: settings.UseAreaPeacemaking = !settings.UseAreaPeacemaking; break;
                case CycleMastery: World.AutoHuntManager.CycleMasterySpell(); break;
                case PrimaryInstrument: World.AutoHuntManager.CycleInstrument(false); break;
                case BackupInstrument: World.AutoHuntManager.CycleInstrument(true); break;
                case SlayerInstruments: settings.UseSlayerInstrumentByTarget = !settings.UseSlayerInstrumentByTarget; break;
                case PlayerHealthDown: settings.PeaceAtPlayerHealthPercent = Clamp(settings.PeaceAtPlayerHealthPercent - 10, 10, 90); break;
                case PlayerHealthUp: settings.PeaceAtPlayerHealthPercent = Clamp(settings.PeaceAtPlayerHealthPercent + 10, 10, 90); break;
                case PetHealthDown: settings.PeaceAtPetHealthPercent = Clamp(settings.PeaceAtPetHealthPercent - 10, 10, 90); break;
                case PetHealthUp: settings.PeaceAtPetHealthPercent = Clamp(settings.PeaceAtPetHealthPercent + 10, 10, 90); break;
                case ThreatDown: settings.PeaceAtIncomingMonsters = Clamp(settings.PeaceAtIncomingMonsters - 1, 1, 10); break;
                case ThreatUp: settings.PeaceAtIncomingMonsters = Clamp(settings.PeaceAtIncomingMonsters + 1, 1, 10); break;
                case PriorityButtonId:
                    AutoHuntPriorityGump priority = UIManager.GetGump<AutoHuntPriorityGump>();
                    if (priority == null) UIManager.Add(new AutoHuntPriorityGump(World));
                    else priority.BringOnTop();
                    break;
            }

            UpdateSummary();
            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
        }

        private void UpdateSummary()
        {
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            _summary.Text = $"불협화음 {OnOff(settings.UseDiscordance)}  진정 {OnOff(settings.UsePeacemaking)}  도발 {OnOff(settings.UseProvocation)}\n마스터리 {OnOff(settings.UseMastery)}: {World.AutoHuntManager.GetMasteryText()}\n기본 악기: {World.AutoHuntManager.GetInstrumentText(false)}\n예비 악기: {World.AutoHuntManager.GetInstrumentText(true)}\n몬스터별 슬레이어 악기 {OnOff(settings.UseSlayerInstrumentByTarget)}\n본체 {settings.PeaceAtPlayerHealthPercent}% 이하 / 펫 {settings.PeaceAtPetHealthPercent}% 이하 / 주변 {settings.PeaceAtIncomingMonsters}마리";
        }

        private NiceButton AddButton(string text, int x, int y, int width, int height, int id)
        {
            var button = new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1) { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true };
            Add(button);
            return button;
        }

        private static string OnOff(bool value) => value ? "켜짐" : "꺼짐";
        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
