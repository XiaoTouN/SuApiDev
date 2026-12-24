using System;
using SuAPI;

// Development probe for the generic SuAPI MovingBlocks feature.
// It observes movable decisions, moving block set Added/Removed events and
// project entity Added/Removed events without carrying container inventory
// (the BetterDispenser Mod owns that business rule).
public sealed class MovingBlocksProbe : ModBase
{
    private const string ProbeName = "MovingBlocksProbe";
    private const int Dispenser = 216;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        MovingBlocks.IsBlockMovable += IsMovable;
        MovingBlocks.MovingBlockSetAdded += OnSetAdded;
        MovingBlocks.MovingBlockSetRemoved += OnSetRemoved;
        MovingBlocks.EntityAdded += OnEntityAdded;
        MovingBlocks.EntityRemoved += OnEntityRemoved;
        Log("loaded: subscribed MovingBlocks events.");
    }

    public override void OnUnload()
    {
        MovingBlocks.IsBlockMovable -= IsMovable;
        MovingBlocks.MovingBlockSetAdded -= OnSetAdded;
        MovingBlocks.MovingBlockSetRemoved -= OnSetRemoved;
        MovingBlocks.EntityAdded -= OnEntityAdded;
        MovingBlocks.EntityRemoved -= OnEntityRemoved;
        Log("unloaded: released MovingBlocks events.");
    }

    private static BlockMovableDecision IsMovable(int value, int pistonFace, int y, out bool isEnd)
    {
        isEnd = false;
        if ((value & 0x3FF) != Dispenser) return BlockMovableDecision.Default;
        return BlockMovableDecision.Allow;
    }

    private static void OnSetAdded(MovingBlockSetEventArgs args) =>
        Log($"set added auth={args.IsAuthority} token={args.Token} pos=({args.X:0.###},{args.Y:0.###},{args.Z:0.###}) blocks={args.Blocks.Count}");

    private static void OnSetRemoved(MovingBlockSetEventArgs args) =>
        Log($"set removed auth={args.IsAuthority} token={args.Token} pos=({args.X:0.###},{args.Y:0.###},{args.Z:0.###}) blocks={args.Blocks.Count}");

    private static void OnEntityAdded(EntityEventArgs args)
    {
        if (!args.HasBlockEntity) return;
        int x = args.BlockEntity.X, y = args.BlockEntity.Y, z = args.BlockEntity.Z;
        bool found = BlockEntities.TryGet(x, y, z, out BlockEntityInfo info);
        Log($"entity added auth={args.IsAuthority} block=({x},{y},{z}) " +
            $"type=0x{args.BlockEntity.ComponentTypeToken:X} inventory={(args.BlockEntity.Inventory != null)} " +
            $"slots=[{SlotSummary(args.BlockEntity.Inventory)}] " +
            $"lookup={found} lookupBlock=({info.X},{info.Y},{info.Z}) lookupType=0x{info.ComponentTypeToken:X} " +
            $"lookupInventory={(info.Inventory != null)} lookupSlots=[{SlotSummary(info.Inventory)}]");
    }

    private static string SlotSummary(Game.IInventory? inventory)
    {
        if (inventory == null) return "none";
        int slots = inventory.SlotsCount;
        return $"count={slots},0=({inventory.GetSlotValue(0):X},{inventory.GetSlotCount(0)})";
    }

    private static void OnEntityRemoved(EntityEventArgs args)
    {
        if (!args.HasBlockEntity) return;
        Log($"entity removed auth={args.IsAuthority} block=({args.BlockEntity.X},{args.BlockEntity.Y},{args.BlockEntity.Z}) " +
            $"type=0x{args.BlockEntity.ComponentTypeToken:X} inventory={(args.BlockEntity.Inventory != null)}");
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(ProbeName, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{ProbeName}] {error.Message}"); }
    }
}
