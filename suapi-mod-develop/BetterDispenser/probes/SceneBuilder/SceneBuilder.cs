using System;
using SuAPI;

// Development-only test helper: builds floating test setups near the spawn column
// using the public SuAPI world terrain API. Not part of the released Mod.
public sealed class SceneBuilder : ModBase
{
    private const string NameOfMod = "SceneBuilder";
    private const int Stone = 1;
    private const int Farmland = 168;
    private const int SoilDataNitrogen0 = 0;

    // Scene A: seed planting at (-155, 80, 450)
    private const int Ax = -155, Ay = 80, Az = 450;
    // Scene B: saltpeter 3x3 farmland centred at (-148, 80, 450)
    private const int Bx = -148, By = 80, Bz = 450;
    // Scene C: piston pushing a dispenser from (-142, 80, 450) to (-141, 80, 450)
    private const int Cx = -143, Cy = 80, Cz = 450;
    // Scene C2: piston pushing a dispenser from (-144, 80, 452) to (-143, 80, 452)
    private const int C2x = -145, C2y = 80, C2z = 452;
    private const bool ActivateC2 = false;

    private static bool s_done;
    private static int s_delay;
    private static bool s_reported;
    private static int s_reportDelay;
    private static bool s_c2_done;
    private static bool s_c2_activated;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        World.Updated += OnWorld;
        Log("loaded");
    }

    public override void OnUnload() => World.Updated -= OnWorld;

    private static void OnWorld(WorldUpdate world)
    {
        if (!world.IsAuthority) return;
        if (!s_done)
        {
            if (++s_delay < 90) return;
            try
            {
                if ((world.Terrain.GetCellValue(Ax, Ay + 2, Az) & 0x3FF) == 216)
                {
                    Log("scene already present");
                }
                else
                {
                    Build(world.Terrain);
                    Log("scene built");
                }
                s_done = true;
            }
            catch (Exception error)
            {
                if (s_delay % 60 == 0) Log($"build retry: {error.Message}");
                return;
            }
        }
        if (!s_c2_done)
        {
            try
            {
                if ((world.Terrain.GetCellValue(C2x, C2y, C2z) & 0x3FF) == 237)
                {
                    s_c2_done = true;
                    Log("C2 already present");
                }
                else
                {
                    BuildC2(world.Terrain);
                    s_c2_done = true;
                    Log("C2 built");
                }
            }
            catch (Exception error)
            {
                if (s_delay % 60 == 0) Log($"C2 retry: {error.Message}");
                return;
            }
        }
        if (ActivateC2 && !s_c2_activated)
        {
            try
            {
                int switchCell = world.Terrain.GetCellValue(C2x, C2y + 1, C2z);
                if (switchCell != 0)
                {
                    int switchOn = SwitchValue(face: 4, on: true);
                    if ((switchCell & ~0x3C00) != switchOn)
                    {
                        world.Terrain.ChangeCell(C2x, C2y + 1, C2z, switchOn);
                        Log($"C2 switch activated from 0x{switchCell:X}");
                    }
                    s_c2_activated = true;
                }
            }
            catch (Exception error)
            {
                if (s_delay % 60 == 0) Log($"C2 activate retry: {error.Message}");
            }
        }
        if (s_reported) return;
        if (++s_reportDelay < 240) return;
        try
        {
            Report(world.Terrain);
            s_reported = true;
        }
        catch (Exception error)
        {
            if (s_reportDelay % 60 == 0) Log($"report retry: {error.Message}");
        }
    }

    private static void Set(WorldTerrain terrain, int x, int y, int z, int value)
    {
        if (terrain.GetCellValue(x, y, z) != value) terrain.ChangeCell(x, y, z, value);
    }

    private static void Build(WorldTerrain t)
    {
        // Clear a wide air box above the platform area so nothing interferes.
        for (int x = -160; x <= -136; x++)
            for (int z = 446; z <= 454; z++)
                for (int y = 81; y <= 86; y++)
                    Set(t, x, y, z, 0);

        // Base floor at y = 79 (stone).
        for (int x = -158; x <= -136; x++)
            for (int z = 447; z <= 453; z++)
                Set(t, x, 79, z, Stone);

        // ---- Scene A: dispenser above farmland shooting a seed downward ----
        Set(t, Ax, Ay, Az, Farmland | (SoilDataNitrogen0 << 14));
        Set(t, Ax, Ay + 1, Az, 0);
        Set(t, Ax, Ay + 2, Az, DispenserValue(direction: 5, shoot: true));
        Set(t, Ax, Ay + 3, Az, SwitchValue(face: 4, on: true));

        // ---- Scene B: 3x3 farmland with dispenser above the centre ----
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                Set(t, Bx + dx, By, Bz + dz, Farmland);
        Set(t, Bx, By + 1, Bz, 0);
        Set(t, Bx, By + 2, Bz, DispenserValue(direction: 5, shoot: true));
        Set(t, Bx, By +3, Bz, SwitchValue(face: 4, on: true));

        // ---- Scene C: piston facing +X pushing a dispenser one block ----
        Set(t, Cx, Cy, Cz, PistonValue(face: 1));
        Set(t, Cx + 1, Cy, Cz, DispenserValue(direction: 3, shoot: true));
        Set(t, Cx + 2, Cy, Cz, 0);
        Set(t, Cx, Cy + 1, Cz, SwitchValue(face: 4, on: true));
    }

    private static void BuildC2(WorldTerrain t)
    {
        for (int x = C2x - 1; x <= C2x + 4; x++)
            for (int z = C2z - 1; z <= C2z + 1; z++)
                for (int y = C2y; y <= C2y + 3; y++)
                    Set(t, x, y, z, 0);
        Set(t, C2x, C2y, C2z, PistonValue(face: 1));
        Set(t, C2x + 1, C2y, C2z, DispenserValue(direction: 3, shoot: true));
        Set(t, C2x, C2y + 1, C2z, SwitchValue(face: 4, on: false));
    }

    private static int DispenserValue(int direction, bool shoot) =>
        216 | (((direction & 7) | (shoot ? 8 : 0)) << 14);

    private static int SwitchValue(int face, bool on) =>
        141 | ((((face & 7) << 1) | (on ? 1 : 0)) << 14);

    private static int PistonValue(int face) =>
        237 | (((face & 7) << 3) << 14);

    private static void Report(WorldTerrain t)
    {
        Log($"REPORT A farmland=0x{t.GetCellValue(Ax, Ay, Az):X} above=0x{t.GetCellValue(Ax, Ay + 1, Az):X} dispenser=0x{t.GetCellValue(Ax, Ay + 2, Az):X}");
        var b = new System.Text.StringBuilder();
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                b.Append($" [ {dx},{dz}]=0x{t.GetCellValue(Bx + dx, By, Bz + dz):X}");
        Log("REPORT B" + b);
        var c = new System.Text.StringBuilder();
        for (int x = -146; x <= -139; x++)
            c.Append($" x{x}=0x{t.GetCellValue(x, Cy, Cz):X}");
        Log("REPORT C" + c + $" pistonAbove=0x{t.GetCellValue(Cx, Cy + 1, Cz):X}");
        var c2 = new System.Text.StringBuilder();
        for (int x = C2x - 1; x <= C2x + 4; x++)
            c2.Append($" x{x}=0x{t.GetCellValue(x, C2y, C2z):X}");
        Log("REPORT C2" + c2 + $" switch=0x{t.GetCellValue(C2x, C2y + 1, C2z):X}");
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(NameOfMod, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{NameOfMod}] {error.Message}"); }
    }
}
