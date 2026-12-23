using SuAPI;

// Probe for the SuAPI GameEffects feature (Phase 5 verification).
// On every projectile hit it exercises both stock effects so local playback,
// block debris particles, and network broadcasts can be checked from logs.
public sealed class GameEffectsProbe : ModBase
{
    private const string ProbeName = "GameEffectsProbe";
    private const string DirtSound = "Audio/Impacts/Dirt";
    private static int s_hits, s_ok, s_failed;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        ProjectileBehaviorHits.Hit += OnHit;
        Log("Probe loaded: subscribed to ProjectileBehaviorHits.Hit for GameEffects.");
        try
        {
            GameEffects.PlayRandomSound("", 0, 0, 0, 1);
            Log("invalid PlayRandomSound was not rejected.");
        }
        catch (ArgumentException)
        {
            Log("invalid PlayRandomSound rejected.");
        }
        catch (Exception error)
        {
            Log($"invalid PlayRandomSound threw {error.GetType().Name}: {error.Message}");
        }
        try
        {
            GameEffects.SpawnDebris(0, 0, 0, 0);
            Log("invalid SpawnDebris was not rejected.");
        }
        catch (ArgumentException)
        {
            Log("invalid SpawnDebris rejected.");
        }
        catch (Exception error)
        {
            Log($"invalid SpawnDebris threw {error.GetType().Name}: {error.Message}");
        }
    }

    public override void OnUnload()
    {
        ProjectileBehaviorHits.Hit -= OnHit;
        Log($"Probe unloaded. hits={s_hits} ok={s_ok} failed={s_failed}");
    }

    private static void OnHit(ProjectileHit hit)
    {
        ++s_hits;
        int value = hit.Value;
        try
        {
            GameEffects.PlayRandomSound(DirtSound, hit.X, hit.Y, hit.Z, 0.5f, 3.0f, 0.0f,
                autoDelay: true, priority: 3);
            GameEffects.SpawnDebris(value, hit.X + 0.5f, hit.Y + 1.5f, hit.Z + 0.5f, 1.25f);
            // P0-1: a block value with data/light bits (>= 1024) must still resolve its contents.
            int dataValue = (value & 0x3FF) | (3 << 14);
            GameEffects.SpawnDebris(dataValue, hit.X + 1.5f, hit.Y + 1.5f, hit.Z + 0.5f, 1.0f);
            ++s_ok;
            Log($"fx #{s_hits} ok at ({hit.X},{hit.Y},{hit.Z}) value=0x{value:X} contents={value & 0x3FF} dataValue=0x{dataValue:X}");
        }
        catch (Exception error)
        {
            ++s_failed;
            Log($"fx #{s_hits} failed: {error.GetType().Name}: {error.Message}");
        }
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(ProbeName, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{ProbeName}] {error.Message}"); }
    }
}
