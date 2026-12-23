using SuAPI;

// Probe for the SuAPI ItemAim feature. It logs every completed aim dispatch for
// the musket contents and declines to override, so the stock aim behavior stays
// unchanged while hook dispatch, validation and OnUnload cleanup are checked.
public sealed class ItemAimProbe : ModBase
{
    private const string ProbeName = "ItemAimProbe";
    private const int Musket = 212;
    // Crafted slot value used to exercise the rule exception path (P0-4).
    private const int ExceptionSentinel = Musket | (0x3FF << 14);
    private static int s_calls;
    private IDisposable? _token;

    public override void OnLoad(IModEventBus eventBus, IModInjector modInjector)
    {
        try { ItemAim.Register(0, new Rule()); Log("invalid contents were not rejected."); }
        catch (ArgumentOutOfRangeException) { Log("invalid contents rejected."); }
        try { ItemAim.Register(Musket, null!); Log("null rule was not rejected."); }
        catch (ArgumentNullException) { Log("null rule rejected."); }
        _token = ItemAim.Register(Musket, new Rule());
        try { ItemAim.Register(Musket, new Rule()); Log("duplicate contents were not rejected."); }
        catch (InvalidOperationException) { Log("duplicate contents rejected."); }
        Log("Probe loaded: registered aim rule for block contents 212.");
    }

    public override void OnUnload()
    {
        _token?.Dispose();
        _token = null;
        Log($"Probe unloaded. aimCalls={s_calls}");
    }

    private sealed class Rule : IItemAimRule
    {
        public bool TryPrepare(in ItemAimContext context, out ItemAimResult result)
        {
            ++s_calls;
            Log($"completed aim slot=0x{context.SlotValue:X} count={context.SlotCount}");
            result = default;
            if (context.SlotValue == ExceptionSentinel)
            {
                Log("rule exception path exercised; host must keep the stock aim path.");
                throw new InvalidOperationException("Probe aim rule exception.");
            }
            if (context.SlotCount > 1)
            {
                // P0-3: exercise a different ViewValue on a stacked slot. The host
                // must write it directly instead of triggering AddSlotItems.
                int view = context.SlotValue ^ (1 << 14);
                result = new ItemAimResult
                {
                    ViewValue = view,
                    ExpectedWritebackValue = context.SlotValue,
                    FinalValue = context.SlotValue,
                    ProjectileValue = 0,
                };
                Log($"stacked override slot=0x{context.SlotValue:X} view=0x{view:X}");
                return true;
            }
            return false;
        }
    }

    private static void Log(string message)
    {
        try { ModManager.Instance.ModLoader.Log(ProbeName, message); }
        catch (Exception error) { Console.Error.WriteLine($"[{ProbeName}] {error.Message}"); }
    }
}
