using SuAPI;

// Probe for the SuAPI ItemDurability feature. It registers a codec for the musket
// contents and checks argument validation and cleanup.
public sealed class ItemDurabilityProbe : ModBase
{
    private const string ProbeName = "ItemDurabilityProbe";
    private const int Musket = 212;
    private IDisposable? _token;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        try { ItemDurability.Register(0, new Rule()); Log("invalid contents were not rejected."); }
        catch (ArgumentOutOfRangeException) { Log("invalid contents rejected."); }
        try { ItemDurability.Register(Musket, null!); Log("null rule was not rejected."); }
        catch (ArgumentNullException) { Log("null rule rejected."); }
        _token = ItemDurability.Register(Musket, new Rule());
        try { ItemDurability.Register(Musket, new Rule()); Log("duplicate contents were not rejected."); }
        catch (InvalidOperationException) { Log("duplicate contents rejected."); }
        Log("Probe loaded: registered durability codec for block contents 212.");
    }

    public override void OnUnload()
    {
        _token?.Dispose();
        _token = null;
        Log("Probe unloaded.");
    }

    private sealed class Rule : IItemDurabilityRule
    {
        public int GetDamage(int value) => 0;

        public int SetDamage(int value, int damage) => value;
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(ProbeName, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{ProbeName}] {error.Message}"); }
    }
}
