using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.Automation;
using GatherBuddy.Plugin;

namespace GatherBuddy.AutoGather;

public partial class AutoGather
{

    private unsafe int SpiritbondMax
    {
        get
        {
            if (!GatherBuddy.Config.AutoGatherConfig.DoMaterialize)
            {
                return 0;
            }

            var inventory = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
            var result = 0;
            for (var slot = 0; slot < inventory->Size; slot++)
            {
                var inventoryItem = inventory->GetInventorySlot(slot);
                if (inventoryItem == null || inventoryItem->ItemId <= 0)
                {
                    continue;
                }

                //GatherBuddy.Log.Debug("Slot " + slot + " has " + inventoryItem->Spiritbond + " Spiritbond");
                if (inventoryItem->SpiritbondOrCollectability == 10000)
                {
                    result++;
                }
            }

            return result;
        }
    }

    private unsafe void DoMateriaExtraction()
    {
        if (!QuestManager.IsQuestComplete(66174))
        {
            GatherBuddy.Config.AutoGatherConfig.DoMaterialize = false;
            Communicator.PrintError("[GatherBuddy Reborn] 마테리아 추출 기능이 활성화되어 있지만 관련 퀘스트를 완료하지 않았습니다. 기능을 비활성화했습니다.");
            return;
        }
        if (MaterializeAddon == null)
        {
            StopNavigation();
            EnqueueActionWithDelay(() => ActionManager.Instance()->UseAction(ActionType.GeneralAction, 14));
            TaskManager.Enqueue(() => MaterializeAddon != null, "MaterializeAddon != null");
            return;
        }

        EnqueueActionWithDelay(() => { if (MaterializeAddon is var addon and not null) { Callback.Fire(&addon->AtkUnitBase, true, 2, 0); } });
        TaskManager.Enqueue(() => !Dalamud.Conditions[ConditionFlag.Occupied39], "!Dalamud.Conditions[ConditionFlag.Occupied39]");
        EnqueueActionWithDelay(() => { });

        if (SpiritbondMax == 1)
        {
            EnqueueActionWithDelay(() => { if (MaterializeAddon is var addon and not null) { Callback.Fire(&addon->AtkUnitBase, true, -1); } });
        }
    }
}
