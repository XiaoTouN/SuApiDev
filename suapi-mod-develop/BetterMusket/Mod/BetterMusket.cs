#nullable enable
using System;
using BetterMusketRules;
using SuAPI;

/// <summary>Better Musket: load up to 9 rounds per drag, fire magazine rounds
/// consecutively and use gunpowder kegs as ammunition through generic SuAPI
/// inventory processing, aim and durability features. The 18-bit item data
/// layout also keeps the vanilla 100-point durability; vanilla DamageActiveTool
/// consumes it through the registered durability codec.</summary>
public sealed class BetterMusket : ModBase
{
    private IDisposable? _processing;
    private IDisposable? _aim;
    private IDisposable? _durability;
    private IDisposable? _hint;

    public override void OnLoad(IModEventBus events, IModInjector injector)
    {
        _processing = ItemProcessing.Register(MusketMagazine.MusketContents, new ProcessingRule());
        _aim = ItemAim.Register(MusketMagazine.MusketContents, new AimRule());
        _durability = ItemDurability.Register(MusketMagazine.MusketContents, new DurabilityRule());
        _hint = events.RegisterWidgetPresentation(Name, PrepareWidget);
    }

    public override void OnUnload()
    {
        _hint?.Dispose();
        _hint = null;
        _durability?.Dispose();
        _durability = null;
        _aim?.Dispose();
        _aim = null;
        _processing?.Dispose();
        _processing = null;
    }

    // Source: bettermusket src/dllmain.cpp onGetCap/onProcess/CapacityFor.
    private sealed class ProcessingRule : IItemProcessingRule
    {
        public int GetCapacity(in ItemProcessingContext context)
        {
            int contents = context.ItemValue & 0x3FF;
            if (!MusketMagazine.IsAmmoItemContents(contents)) return 0;
            if (!MusketMagazine.DecodeValue(context.SlotValue, out MusketState state)) return 0;
            return MusketMagazine.CapacityFor(in state, (uint)context.ItemValue, contents, out _);
        }

        public int Process(in ItemProcessingContext context)
        {
            int contents = context.ItemValue & 0x3FF;
            if (!MusketMagazine.IsAmmoItemContents(contents))
                throw new InvalidOperationException($"Unsupported item contents {contents}.");
            if (!MusketMagazine.DecodeValue(context.SlotValue, out MusketState state))
                throw new InvalidOperationException($"Unsupported musket item data 0x{context.SlotValue:X}.");
            int capacity = MusketMagazine.CapacityFor(in state, (uint)context.ItemValue, contents, out int kind);
            int count = Math.Min(context.Count, capacity);
            if (count <= 0)
                throw new InvalidOperationException(
                    $"Processing {context.Count} items exceeded the accepted capacity {capacity}.");
            if (contents == MusketMagazine.GunpowderContents) state.Gp += count;
            else if (contents == MusketMagazine.CottonContents) state.Wad += count;
            else { state.Bul += count; state.Kind = kind; }
            return (int)MusketMagazine.DataToValue(MusketMagazine.EncodeData(state));
        }

        public bool AcceptsBulkRemoval(int itemValue) =>
            MusketMagazine.IsAmmoItemContents(itemValue & 0x3FF);
    }

    // Source: bettermusket src/dllmain.cpp onAim (Completed branch) and DecodeData/EncodeData.
    private sealed class AimRule : IItemAimRule
    {
        public bool TryPrepare(in ItemAimContext context, out ItemAimResult result)
        {
            result = default;
            uint value = (uint)context.SlotValue;
            uint data = value >> 14;
            if ((data & 4u) == 0u) return false; // hammer not cocked: stock Completed does not fire
            if (!MusketMagazine.DecodeValue(context.SlotValue, out MusketState state)) return false;

            bool ready = state.Gp > 0 && state.Wad > 0 && state.Bul > 0;
            MusketState final = state;
            final.Hammer = 0;
            uint viewData;
            bool keg = false;
            uint kegValue = 0;
            if (ready)
            {
                final.Gp--;
                final.Wad--;
                final.Bul--;
                if (final.Bul == 0) final.Kind = MusketMagazine.KindMusketBall;
                uint typeCode;
                if (state.Kind <= MusketMagazine.KindBuckshotBall)
                {
                    typeCode = (uint)state.Kind + 1u;
                }
                else
                {
                    typeCode = 1u; // gunpowder keg uses the single MusketBall view; the projectile is replaced
                    keg = true;
                    kegValue = (uint)MusketMagazine.KegContentsOfKind(state.Kind);
                }
                viewData = (data & ~0xF3u) | 0x03u | 0x04u | (typeCode << 4);
            }
            else
            {
                int viewStage;
                if (state.Gp > 0)
                {
                    if (state.Wad > 0)
                    {
                        viewStage = 2;
                        final.Gp--;
                        final.Wad--;
                    }
                    else
                    {
                        viewStage = 1;
                        final.Gp--;
                    }
                }
                else
                {
                    viewStage = 0;
                }
                final.Kind = MusketMagazine.KindMusketBall;
                viewData = (data & ~3u) | (uint)viewStage;
            }

            uint finalValue = MusketMagazine.DataToValue(MusketMagazine.EncodeData(final));
            uint viewValue = MusketMagazine.DataToValue(viewData);
            uint expectedWriteback = MusketMagazine.DataToValue(viewData & ~7u);
            result = new ItemAimResult
            {
                ViewValue = (int)viewValue,
                ExpectedWritebackValue = (int)expectedWriteback,
                FinalValue = (int)finalValue,
                ProjectileValue = keg ? (int)kegValue : 0,
            };
            return true;
        }
    }

    // Source: BlocksManager.DamageItem uses Block.GetDamage/SetDamage; storing the
    // vanilla durability damage inside the packed musket state preserves the stock
    // ComponentMiner.DamageActiveTool loss, durability bar and item breaking.
    private sealed class DurabilityRule : IItemDurabilityRule
    {
        public int GetDamage(int value)
        {
            if (!MusketMagazine.DecodeValue(value, out MusketState state)) return 0;
            return state.Damage;
        }

        public int SetDamage(int value, int damage)
        {
            if (!MusketMagazine.DecodeValue(value, out MusketState state))
                throw new InvalidOperationException($"Unsupported musket item data 0x{value:X}.");
            state.Damage = Math.Clamp(damage, 0, MusketMagazine.MaxDamage);
            return (int)MusketMagazine.DataToValue(MusketMagazine.EncodeData(state));
        }
    }

    // The low data bits are part of the packed magazine payload now, so vanilla
    // MusketWidget instructions cannot read the stage from GetLoadState. Correct the
    // label from the slot value before it is measured, keeping the stock localized
    // strings for every language the game ships with (unknown languages use English).
    private static readonly string[][] HintTexts =
    {
        new[] { "Load gunpowder", "Load cotton wad", "Load bullet", "Ready to fire" },
        new[] { "装填火药", "装填棉花", "装填子弹", "准备就绪" },
        new[] { "Cargar pólvora", "Cargar taco de algodón", "Cargar bala", "Listo para disparar" },
        new[] { "Порох не загружен", "Комок хлопка не загружен", "Пуля не загружена", "Мушкет готов к стрельбе" },
    };

    private static void PrepareWidget(Game.Widget widget)
    {
        if (widget is not Game.LabelWidget label) return;
        if (label.Name != "InstructionsLabel") return;
        if (label.ParentWidget is not Game.InventorySlotWidget slot) return;
        bool inMusket = false;
        for (Game.Widget? parent = slot.ParentWidget; parent != null; parent = parent.ParentWidget)
            if (parent is Game.MusketWidget) { inMusket = true; break; }
        if (!inMusket || slot.SlotCount <= 0) return;
        int value = slot.SlotValue;
        if ((value & 0x3FF) != MusketMagazine.MusketContents) return;
        if (!MusketMagazine.DecodeValue(value, out MusketState state)) return;
        int stage = MusketMagazine.DeriveStage(in state);
        string shown = label.Text;
        string? corrected = null;
        foreach (string[] row in HintTexts)
        {
            for (int i = 0; i < row.Length; ++i)
                if (row[i] == shown) { corrected = row[stage]; break; }
            if (corrected != null) break;
        }
        corrected ??= HintTexts[0][stage];
        if (corrected != shown) label.Text = corrected;
    }
}
