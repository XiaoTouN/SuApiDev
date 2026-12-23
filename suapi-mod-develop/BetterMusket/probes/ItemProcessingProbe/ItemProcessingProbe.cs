using SuAPI;

// Probe for the SuAPI ItemProcessing feature. It registers a benign rule for the
// musket contents and logs every capacity/process/bulk query so the host hook
// wiring, argument validation and OnUnload cleanup can be checked.
public sealed class ItemProcessingProbe : ModBase
{
    private const string ProbeName = "ItemProcessingProbe";
    private const int Musket = 212;
    // Crafted slot value used to exercise the negative rule/exception path (P1-4).
    private const int NegativeSentinel = Musket | (0x3FF << 14);
    private static int s_capacityQueries, s_processQueries, s_bulkQueries;
    private IDisposable? _token;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        try { ItemProcessing.Register(0, new Rule()); Log("invalid contents were not rejected."); }
        catch (ArgumentOutOfRangeException) { Log("invalid contents rejected."); }
        try { ItemProcessing.Register(Musket, null!); Log("null rule was not rejected."); }
        catch (ArgumentNullException) { Log("null rule rejected."); }
        _token = ItemProcessing.Register(Musket, new Rule());
        try { ItemProcessing.Register(Musket, new Rule()); Log("duplicate contents were not rejected."); }
        catch (InvalidOperationException) { Log("duplicate contents rejected."); }
        Log("Probe loaded: registered rule for block contents 212.");
    }

    public override void OnUnload()
    {
        _token?.Dispose();
        _token = null;
        Log($"Probe unloaded. capacity={s_capacityQueries} process={s_processQueries} bulk={s_bulkQueries}");
    }

    private sealed class Rule : IItemProcessingRule
    {
        public int GetCapacity(in ItemProcessingContext context)
        {
            ++s_capacityQueries;
            Log($"capacity slot=0x{context.SlotValue:X} count={context.SlotCount} item=0x{context.ItemValue:X}");
            if (context.SlotValue == NegativeSentinel)
            {
                Log("negative capacity rule exercised; host must treat the slot as accepting nothing.");
                return -1;
            }
            return 0;
        }

        public int Process(in ItemProcessingContext context)
        {
            ++s_processQueries;
            Log($"process slot=0x{context.SlotValue:X} count={context.Count} item=0x{context.ItemValue:X}");
            if (context.SlotValue == NegativeSentinel)
            {
                Log("process exception rule exercised; host must leave the slot unchanged.");
                throw new InvalidOperationException("Probe negative process rule.");
            }
            return context.SlotValue;
        }

        public bool AcceptsBulkRemoval(int itemValue)
        {
            ++s_bulkQueries;
            return (itemValue & 0x3FF) == 109;
        }
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(ProbeName, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{ProbeName}] {error.Message}"); }
    }
}
