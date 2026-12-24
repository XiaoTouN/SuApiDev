using System;
using System.Numerics;
using System.Text;
using SuAPI;

// Windows PC test harness for the PR #15 rework. Builds isolated piston scenes
// on the existing test platform and logs terrain/inventory results.
public sealed class PcReworkTest : ModBase
{
    private const string NameOfMod = "PcReworkTest";
    private const int Stone = 1;
    private const int Piston = 237;
    private const int Dispenser = 216;
    private const int Chest = 45;
    private const int SwitchBlock = 141;
    private const int Wire = 133;

    private const int Y = 80;
    private const int ChainZ = 447, EmptyZ = 448, StickyZ = 449, ChestZ = 451;
    private const int PistonX = -157;

    private static bool s_initialized;
    private static bool s_built;
    private static bool s_existing;
    private static int s_delay;
    private static int s_tick;
    private static int s_builtAt;
    private static bool s_activated, s_stickyOff, s_pickTested, s_reported, s_reloadOnly;
    private static int s_activateAt;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        World.Updated += OnWorld;
        MovingBlocks.MovingBlockSetAdded += OnSetAdded;
        MovingBlocks.MovingBlockSetRemoved += OnSetRemoved;
        MovingBlocks.EntityAdded += OnEntityAdded;
        Log("loaded");
    }

    public override void OnUnload()
    {
        World.Updated -= OnWorld;
        MovingBlocks.MovingBlockSetAdded -= OnSetAdded;
        MovingBlocks.MovingBlockSetRemoved -= OnSetRemoved;
        MovingBlocks.EntityAdded -= OnEntityAdded;
        Log("unloaded");
    }

    private static void OnSetAdded(MovingBlockSetEventArgs args)
    {
        var text = new StringBuilder();
        for (int i = 0; i < args.Blocks.Count; ++i)
        {
            MovingBlock block = args.Blocks[i];
            text.Append($" [{block.OffsetX},{block.OffsetY},{block.OffsetZ}]=0x{block.Value:X}");
        }
        Log($"EVT set-added auth={args.IsAuthority} token={args.Token} pos=({args.X:0.###},{args.Y:0.###},{args.Z:0.###}){text}");
    }

    private static void OnSetRemoved(MovingBlockSetEventArgs args)
    {
        Log($"EVT set-removed auth={args.IsAuthority} token={args.Token} pos=({args.X:0.###},{args.Y:0.###},{args.Z:0.###}) blocks={args.Blocks.Count}");
    }

    private static void OnEntityAdded(EntityEventArgs args)
    {
        if (!args.HasBlockEntity || args.BlockEntity.Inventory is not { } inventory) return;
        int x = args.BlockEntity.X, y = args.BlockEntity.Y, z = args.BlockEntity.Z;
        if (x < -160 || x > -150 || z < 446 || z > 453) return;
        var text = new StringBuilder();
        int slots = inventory.SlotsCount;
        for (int i = 0; i < slots; ++i)
        {
            int value = inventory.GetSlotValue(i);
            int count = inventory.GetSlotCount(i);
            if (value != 0 && count > 0) text.Append($" s{i}=0x{value:X}x{count}");
        }
        Log($"EVT entity-added auth={args.IsAuthority} ({x},{y},{z}) type=0x{args.BlockEntity.ComponentTypeToken:X} slots={slots}{text}");
    }

    private static void OnWorld(WorldUpdate world)
    {
        if (!world.IsAuthority) return;
        if (!s_initialized)
        {
            s_initialized = true;
        }
        if (!s_built && !s_existing)
        {
            if (++s_delay < 120) return;
            int chainPiston = world.Terrain.GetCellValue(PistonX, Y, ChainZ);
            if ((chainPiston & 0x3FF) == Piston)
            {
                s_existing = true;
                int data = (chainPiston >> 14) & 0x3FFFF;
                s_reloadOnly = (data & 1) != 0;
            }
        }
        if (s_existing && s_reloadOnly)
        {
            if (++s_tick == 240) Report(world.Terrain, "reload");
            return;
        }
        if (!s_built)
        {
            if (!s_existing)
            {
                if (++s_delay < 90) return;
                try
                {
                    Build(world.Terrain);
                    s_built = true;
                    s_builtAt = 0;
                    s_activateAt = 6000;
                    Log("scenes built (switches off, waiting for manual save)");
                }
                catch (Exception error)
                {
                    if (s_delay % 60 == 0) Log($"build retry: {error.Message}");
                }
                return;
            }
            s_built = true;
            s_builtAt = 0;
            s_activateAt = 160;
            s_activated = false;
            s_stickyOff = false;
            s_pickTested = false;
            s_reported = false;
            Log("scenes already present; starting activation run");
        }
        ++s_tick;
        s_builtAt++;
        try
        {
            if (!s_activated && s_builtAt == s_activateAt)
            {
                Activate(world.Terrain, ChainZ, true);
                Activate(world.Terrain, EmptyZ, true);
                Activate(world.Terrain, StickyZ, true);
                Activate(world.Terrain, ChestZ, true);
                s_activated = true;
                Log("switches activated chain/empty/sticky/chest");
            }
            if (!s_stickyOff && s_builtAt == 380 && s_activated)
            {
                Activate(world.Terrain, StickyZ, false);
                s_stickyOff = true;
                Log("sticky switch OFF requested");
            }
            if (!s_pickTested && s_builtAt == 420 && s_activated)
            {
                s_pickTested = true;
                try
                {
                    Pickables.Add(Stone, 2, -152.5f, 82f, 449.5f, Vector3.Zero);
                    Log("PICKABLE add ok");
                }
                catch (Exception error) { Log($"PICKABLE add failed: {error.Message}"); }
                try
                {
                    Pickables.Add(0, 1, -152.5f, 82f, 449.5f);
                    Log("PICKABLE invalid NOT rejected");
                }
                catch (Exception error) { Log($"PICKABLE invalid rejected: {error.GetType().Name}"); }
            }
            if (!s_reported && s_builtAt == 600 && s_activated)
            {
                Report(world.Terrain, "run");
                s_reported = true;
            }
        }
        catch (Exception error)
        {
            if (s_builtAt % 60 == 0) Log($"step retry: {error.Message}");
        }
    }

    private static void Set(WorldTerrain t, int x, int y, int z, int value)
    {
        if (t.GetCellValue(x, y, z) != value) t.ChangeCell(x, y, z, value);
    }

    private static void Clear(WorldTerrain t, int x, int z)
    {
        for (int y = Y; y <= Y + 2; ++y) Set(t, x, y, z, 0);
    }

    private static int PistonValue(int face, bool pulling)
    {
        int data = (face & 7) << 3;
        if (pulling) data |= 1 << 1;
        return Piston | (data << 14);
    }

    private static int DispenserValue(int direction, bool shoot) =>
        Dispenser | ((((direction & 7) | (shoot ? 8 : 0)) << 14));

    private static int SwitchValue(int face, bool on) =>
        SwitchBlock | ((((face & 7) << 1) | (on ? 1 : 0)) << 14);

    private static void Activate(WorldTerrain t, int z, bool on)
    {
        if (z == StickyZ) Set(t, PistonX - 1, Y + 1, z, SwitchValue(face: 4, on));
        else Set(t, PistonX - 1, Y, z, SwitchValue(face: 3, on));
    }

    private static void Build(WorldTerrain t)
    {
        for (int z = 446; z <= 451; ++z)
            for (int x = -158; x <= -153; ++x)
                Set(t, x, 79, z, Stone);

        // Chain: piston -> dispenser A -> dispenser B -> air
        Clear(t, -158, ChainZ); Clear(t, -157, ChainZ); Clear(t, -156, ChainZ);
        Clear(t, -155, ChainZ); Clear(t, -154, ChainZ);
        Set(t, PistonX, Y, ChainZ, PistonValue(1, false));
        Set(t, -156, Y, ChainZ, DispenserValue(0, false));
        Set(t, -155, Y, ChainZ, DispenserValue(0, false));
        Set(t, PistonX - 1, Y, ChainZ, SwitchValue(face: 3, on: false));

        // Empty push
        Clear(t, -158, EmptyZ); Clear(t, -157, EmptyZ); Clear(t, -156, EmptyZ); Clear(t, -155, EmptyZ);
        Set(t, PistonX, Y, EmptyZ, PistonValue(1, false));
        Set(t, -156, Y, EmptyZ, DispenserValue(0, false));
        Set(t, PistonX - 1, Y, EmptyZ, SwitchValue(face: 3, on: false));

        // Sticky: switch mounted on a wire block behind the piston so it survives extension
        Clear(t, -158, StickyZ); Clear(t, -157, StickyZ); Clear(t, -156, StickyZ); Clear(t, -155, StickyZ);
        Set(t, PistonX, Y, StickyZ, PistonValue(1, true));
        Set(t, -156, Y, StickyZ, DispenserValue(0, false));
        Set(t, PistonX - 1, Y, StickyZ, Wire | (0x12 << 14));
        Set(t, PistonX - 1, Y + 1, StickyZ, SwitchValue(face: 4, on: false));

        // Chest (unregistered contents)
        Clear(t, -158, ChestZ); Clear(t, -157, ChestZ); Clear(t, -156, ChestZ); Clear(t, -155, ChestZ);
        Set(t, PistonX, Y, ChestZ, PistonValue(1, false));
        Set(t, -156, Y, ChestZ, Chest);
        Set(t, PistonX - 1, Y, ChestZ, SwitchValue(face: 3, on: false));
    }

    private static void Report(WorldTerrain t, string label)
    {
        Log($"REPORT {label} chain:" + Row(t, ChainZ, -157, -153) + " empty:" + Row(t, EmptyZ, -157, -154) +
            " sticky:" + Row(t, StickyZ, -157, -154) + " chest:" + Row(t, ChestZ, -157, -154) +
            $" pickCell=0x{t.GetCellValue(-152, Y, 449):X}" +
            $" sw: c=0x{t.GetCellValue(PistonX - 1, Y, ChainZ):X} e=0x{t.GetCellValue(PistonX - 1, Y, EmptyZ):X}" +
            $" s=0x{t.GetCellValue(PistonX - 1, Y + 1, StickyZ):X} h=0x{t.GetCellValue(PistonX - 1, Y, ChestZ):X}");
    }

    private static string Row(WorldTerrain t, int z, int fromX, int toX)
    {
        var b = new StringBuilder();
        for (int x = fromX; x <= toX; ++x) b.Append($" {x}=0x{t.GetCellValue(x, Y, z):X}");
        return b.ToString();
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(NameOfMod, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{NameOfMod}] {error.Message}"); }
    }
}
