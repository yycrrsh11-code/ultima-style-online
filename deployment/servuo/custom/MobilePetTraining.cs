using System;
using System.Collections.Generic;
using Server.Commands;
using Server.Gumps;
using Server.Network;

namespace Server.Mobiles
{
    // Compact, project-owned launcher. All point spending and serialization
    // remain in the existing native animal training system.
    public static class MobilePetTraining
    {
        public static void Initialize()
        {
            CommandSystem.Register("PetTrain", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile owner)
                    Open(owner);
            });
        }

        private static bool Ready(PlayerMobile owner)
        {
            return owner != null && !owner.Deleted && owner.Alive &&
                owner.NetState != null && owner.NetState.Running &&
                owner.Map != null && owner.Map != Map.Internal &&
                PetTrainingHelper.Enabled && !World.Loading && !World.Saving && !Core.Closing;
        }

        private static bool Nearby(PlayerMobile owner, BaseCreature pet)
        {
            return Ready(owner) && pet != null && !pet.Deleted && pet.Alive &&
                !pet.IsDeadBondedPet && !pet.IsStabled && pet.Controlled &&
                !pet.Summoned && pet.ControlMaster == owner && pet.Map == owner.Map &&
                owner.InRange(pet, 8) && owner.CanSee(pet) && owner.InLOS(pet);
        }

        private static bool Trainable(BaseCreature pet)
        {
            var def = PetTrainingHelper.GetTrainingDefinition(pet);
            return def != null && def.Class != Class.Untrainable;
        }

        public static void Open(PlayerMobile owner)
        {
            if (!Ready(owner))
            {
                if (owner != null && !owner.Deleted)
                    owner.SendMessage("살아 있는 캐릭터와 활성화된 동물 훈련 기능이 필요합니다.");
                return;
            }
            owner.CloseGump(typeof(TrainingMenu));
            owner.SendGump(new TrainingMenu(owner));
        }

        private sealed class TrainingMenu : Gump
        {
            private readonly PlayerMobile _owner;
            private readonly List<BaseCreature> _pets = new List<BaseCreature>();
            private readonly DateTime _expires = DateTime.UtcNow.AddMinutes(2);
            private bool _handled;

            internal TrainingMenu(PlayerMobile owner) : base(12, 12)
            {
                _owner = owner;
                AddPage(0);
                AddBackground(0, 0, 340, 420, 5054);
                AddLabel(16, 12, 63, "동행 펫 훈련");
                AddLabel(16, 38, 1153, "8칸 이내 · 슬롯 " + owner.Followers + "/" + owner.FollowersMax);
                AddLabel(16, 64, 1153, "훈련 시작 후 실제 전투로 성장합니다.");
                foreach (Mobile follower in owner.AllFollowers)
                {
                    if (follower is BaseCreature pet && Nearby(owner, pet) &&
                        !_pets.Contains(pet) && _pets.Count < 5)
                        _pets.Add(pet);
                }
                for (int i = 0; i < _pets.Count; i++)
                {
                    BaseCreature pet = _pets[i];
                    var profile = PetTrainingHelper.GetTrainingProfile(pet);
                    int y = 95 + 53 * i;
                    string name = String.IsNullOrEmpty(pet.Name) ? "동행 펫" : pet.Name;
                    if (name.Length > 16)
                        name = name.Substring(0, 15) + "…";
                    AddLabel(16, y, 1153, name + "  [" + pet.ControlSlots + "/" + pet.ControlSlotsMax + "]");
                    string status = !Trainable(pet) ? "훈련 불가" :
                        profile != null && profile.HasBegunTraining ?
                            (profile.CanApplyOptions ? "배분 가능 · " + profile.TrainingPoints + "P" :
                                "진행 " + (profile.TrainingProgressMax > 0 ?
                                    Math.Max(0, Math.Min(100, profile.TrainingProgressPercentile * 100)) : 0).ToString("F1") + "%") :
                            pet.ControlSlots >= pet.ControlSlotsMax ? "최종 단계" : "훈련 대기";
                    AddLabel(16, y + 23, 63, status);
                    if (Trainable(pet))
                    {
                        AddButton(240, y + 19, 4005, 4007, 100 + i, GumpButtonType.Reply, 0);
                        AddLabel(274, y + 19, 1153, "상세");
                    }
                }
                if (_pets.Count == 0)
                    AddLabel(16, 134, 1153, "가까이에 살아 있는 소유 펫이 없습니다.");
                AddButton(16, 380, 4005, 4007, 1, GumpButtonType.Reply, 0);
                AddLabel(50, 380, 1153, "새로고침");
                AddButton(190, 380, 4017, 4019, 0, GumpButtonType.Reply, 0);
                AddLabel(224, 380, 1153, "닫기");
            }

            public override void OnResponse(NetState sender, RelayInfo info)
            {
                if (_handled || info.ButtonID == 0 || sender == null ||
                    sender.Mobile != _owner || sender != _owner.NetState ||
                    !Ready(_owner) || DateTime.UtcNow > _expires)
                    return;

                _handled = true;
                if (info.ButtonID == 1)
                {
                    Open(_owner);
                    return;
                }

                int index = info.ButtonID - 100;
                if (index < 0 || index >= _pets.Count)
                    return;

                BaseCreature pet = _pets[index];
                if (!Nearby(_owner, pet) || !Trainable(pet))
                {
                    _owner.SendMessage("훈련할 수 있는 소유 펫을 가까이 데려오세요.");
                    Open(_owner);
                    return;
                }

                // Route through the normal lore window, including the stock
                // slot-increase warning and all native training constraints.
                _owner.CloseGump(typeof(NewAnimalLoreGump));
                _owner.CloseGump(typeof(PetTrainingOptionsGump));
                _owner.CloseGump(typeof(PetTrainingPlanningGump));
                _owner.CloseGump(typeof(PetTrainingConfirmationGump));
                _owner.CloseGump(typeof(PetTrainingConfirmGump));
                BaseGump.SendGump(new NewAnimalLoreGump(_owner, pet));
            }
        }
    }
}
