using SuAPI;

// Probe for the SuAPI ProjectileHit feature (Phase 1 verification).
// It logs every dispatched hit and, for a dispenser-fired seed hitting the top
// of farmland with an empty cell above, verifies ChangeCell + Consume.
public sealed class ProjectileHitProbe : ModBase
{
    private const string ProbeName = "ProjectileHitProbe";
    private const int Soil = 168;
    private const int Seeds = 173;
    private const int TallGrass = 19 | (8 << 14);
    private static int s_hits, s_audits, s_plants, s_consumes;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        ProjectileBehaviorHits.Hit += OnHit;
        ProjectileBehaviorHits.Hit += OnAudit;
        Log("Probe loaded: subscribed two handlers to ProjectileBehaviorHits.Hit.");
    }

    public override void OnUnload()
    {
        ProjectileBehaviorHits.Hit -= OnHit;
        ProjectileBehaviorHits.Hit -= OnAudit;
        Log($"Probe unloaded. hits={s_hits} audits={s_audits} plants={s_plants} consumes={s_consumes}");
    }

    private static void OnAudit(ProjectileHit hit) => s_audits++;

    private static void OnHit(ProjectileHit hit)
    {
        s_hits++;
        Log($"enter #{s_hits} value=0x{hit.Value:X} owner={hit.HasOwner} pos=({hit.X},{hit.Y},{hit.Z}) face={hit.Face}");
        int contents = hit.Value & 0x3FF;
        int seedType = hit.Value >> 14;
        int target;
        try
        {
            target = hit.ReadCell(hit.X, hit.Y, hit.Z);
            Log($"hit #{s_hits} value=0x{hit.Value:X} contents={contents} seedType={seedType} owner={hit.HasOwner} " +
                $"pos=({hit.X},{hit.Y},{hit.Z}) face={hit.Face} target=0x{target:X} audits={s_audits}");
        }
        catch (Exception error)
        {
            Log($"read failed: {error.GetType().Name}: {error.Message}");
            return;
        }

        if (hit.HasOwner || hit.Face != 4 || contents != Seeds || seedType > 7) return;
        if ((target & 0x3FF) != Soil || hit.Y >= 255) return;
        int above = hit.ReadCell(hit.X, hit.Y + 1, hit.Z);
        if ((above & 0x3FF) != 0)
        {
            Log($"plant skipped: cell above occupied (0x{above:X}).");
            return;
        }

        hit.ChangeCell(hit.X, hit.Y + 1, hit.Z, TallGrass);
        int readback = hit.ReadCell(hit.X, hit.Y + 1, hit.Z);
        s_plants++;
        Log($"plant ChangeCell readback=0x{readback:X} expected=0x{TallGrass:X}");
        hit.Consume();
        s_consumes++;
        Log("consumed projectile (ToRemove=1).");
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(ProbeName, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{ProbeName}] {error.Message}"); }
    }
}
