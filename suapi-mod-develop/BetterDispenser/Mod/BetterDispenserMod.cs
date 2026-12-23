using System;
using System.IO;
using SuAPI;
using SuAPI.GameControl;

// Source: betterdispenser src/dllmain.cpp (DoPlant, DoFertilize, onHitByProjectile).
// F1: dispenser-fired seeds plant on farmland; dispenser-fired saltpeter fertilizes a 3x3 farmland patch.
public sealed class BetterDispenserMod : ModBase
{
    private const int BlockSoil = 168;
    private const int BlockSaltpeter = 102;
    private const int BlockSeeds = 173;
    private const int BlockDispenser = 216;
    private const int FaceTop = 4;

    // SeedsBlock.GetPlacementValue for seedType = value >> 14 (0..7).
    private static readonly int[] PlantValues =
    {
        19 | (8 << 14),
        20 | (1 << 14),
        24 | (1 << 14),
        25 | (1 << 14),
        174,
        174,
        204,
        131 | (7 << 14),
    };

    private static bool s_fxChecked;
    private static bool s_fxEnabled = true;
    private IDisposable? _piston;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        ProjectileBehaviorHits.Hit += OnHit;
        _piston = PistonBlocks.RegisterContainer(BlockDispenser);
    }

    public override void OnUnload()
    {
        ProjectileBehaviorHits.Hit -= OnHit;
        _piston?.Dispose();
        _piston = null;
    }

    private static void OnHit(ProjectileHit hit)
    {
        if (hit.HasOwner || hit.Face != FaceTop) return;
        int hitValue = hit.ReadCell(hit.X, hit.Y, hit.Z);
        if ((hitValue & 0x3FF) != BlockSoil) return;

        int contents = hit.Value & 0x3FF;
        if (contents == BlockSeeds) Plant(hit);
        else if (contents == BlockSaltpeter) Fertilize(hit);
    }

    private static void Plant(ProjectileHit hit)
    {
        int seedType = hit.Value >> 14;
        if ((uint)seedType >= (uint)PlantValues.Length) return;
        if (hit.Y >= 255) return;
        int above = hit.ReadCell(hit.X, hit.Y + 1, hit.Z);
        if ((above & 0x3FF) != 0) return;

        hit.ChangeCell(hit.X, hit.Y + 1, hit.Z, PlantValues[seedType]);
        hit.Consume();
    }

    private static void Fertilize(ProjectileHit hit)
    {
        int soilCells = 0;
        for (int dx = -1; dx <= 1; ++dx)
        {
            for (int dz = -1; dz <= 1; ++dz)
            {
                int x = hit.X + dx, z = hit.Z + dz;
                uint value = (uint)hit.ReadCell(x, hit.Y, z);
                if ((value & 0x3FF) != BlockSoil) continue;
                ++soilCells;
                // SubsystemFertilizerBlockBehavior.OnUse: set nitrogen data bits 1..2 to 3.
                uint nitrogen = (value & 0x3FFFu) | ((((value >> 14) & ~6u) | 6u) << 14);
                if ((nitrogen & 0xFFFFC3FFu) == (value & 0xFFFFC3FFu)) continue;
                hit.ChangeCell(x, hit.Y, z, unchecked((int)nitrogen));
            }
        }
        if (soilCells == 0) return;
        ApplyFertilizerFx(hit);
        hit.Consume();
    }

    // Source: betterdispenser src/dllmain.cpp FertilizerFx: saltpeter FX parameters
    // and the data/BetterDispenser/no_fx.flag switch.
    private static void ApplyFertilizerFx(ProjectileHit hit)
    {
        if (!s_fxChecked)
        {
            try
            {
                string root = GameControls.StorageRoot();
                string flag = Path.Combine(root, "data", "BetterDispenser", "no_fx.flag");
                s_fxEnabled = !File.Exists(flag);
                s_fxChecked = true;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"[BetterDispenser] Could not inspect no_fx.flag: {error.Message}");
                return;
            }
        }
        if (!s_fxEnabled) return;
        try
        {
            GameEffects.PlayRandomSound("Audio/Impacts/Dirt", hit.X, hit.Y, hit.Z, 0.5f, 3.0f, 0.0f,
                autoDelay: true, priority: 3);
            GameEffects.SpawnDebris(hit.Value, hit.X + 0.5f, hit.Y + 1.5f, hit.Z + 0.5f, 1.25f);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"[BetterDispenser] Effects failed: {error.Message}");
        }
    }
}
