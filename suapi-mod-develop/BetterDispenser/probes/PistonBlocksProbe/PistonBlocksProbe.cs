using SuAPI;

// Probe for the SuAPI PistonBlocks feature (Phase 3 verification).
// Registers the dispenser (216) so piston push/pull carries its inventory.
public sealed class PistonBlocksProbe : ModBase
{
    private const string ProbeName = "PistonBlocksProbe";
    private const int Dispenser = 216;
    private IDisposable? _registration;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        _registration = PistonBlocks.RegisterContainer(Dispenser);
        Log("Probe loaded: registered dispenser contents 216 for piston carry.");
    }

    public override void OnUnload()
    {
        _registration?.Dispose();
        _registration = null;
        Log("Probe unloaded: released dispenser contents 216.");
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(ProbeName, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{ProbeName}] {error.Message}"); }
    }
}
