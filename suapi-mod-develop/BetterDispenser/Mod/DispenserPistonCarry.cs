using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using SuAPI;
using SuAPI.GameControl;

// Carries a dispenser's inventory across a piston move using the generic
// MovingBlocks events, BlockEntities inventory access and Pickables.Add.
// Source: SubsystemPistonBlockBehavior.MovePiston/StopPiston,
// SubsystemMovingBlocks.AddMovingBlockSet/RemoveMovingBlockSet,
// SubsystemMovingBlocks.Load/Save, SubsystemGameInfo.DirectoryName and
// ComponentInventoryBase.DropAllItems/Load.
internal sealed class DispenserPistonCarry
{
    private const int BlockDispenser = 216;
    private const int StaleTimeoutMs = 15000;
    private const int SweepIntervalMs = 250;
    private const string SidecarFileName = "BetterDispenser.carry.xml";
    private const string PendingFileName = "BetterDispenser.carry.pending.xml";
    private const float SetMatchTolerance = 0.01f;
    private const int SidecarVersion = 1;

    private enum CarryState
    {
        WaitingForStop,
        WaitingForEntity,
        Dropping
    }

    private sealed class CarriedSlot
    {
        public int Slot;
        public int Value;
        public int Count;
    }

    private sealed class CarryEntry
    {
        public ulong Token;
        public int OffsetX, OffsetY, OffsetZ;
        public int SourceX, SourceY, SourceZ;
        public int TargetX, TargetY, TargetZ;
        public ulong ComponentType;
        public CarryState State;
        public long CreatedAtMs;
        public readonly List<CarriedSlot> Slots = new();
        public bool TimeoutReported;
        public float SetX, SetY, SetZ;
        public float SetTargetX, SetTargetY, SetTargetZ;
        public ulong SetBlockHash;
    }

    private sealed class SaveRecord
    {
        public bool Authority;
        public bool Staged;
        public string? Error;
        public string? Directory;
        public string? PendingPath;
        public List<CarryEntry>? Entries;
    }

    private readonly List<CarryEntry> _entries = new();
    private readonly List<SaveRecord> _saveQueue = new();
    private long _lastSweepMs;
    private bool _loaded;
    private bool _sidecarLoaded;
    private bool _simulationStarted;
    private bool _isAuthority;

    public void Load()
    {
        if (_loaded) return;
        _loaded = true;
        MovingBlocks.IsBlockMovable += IsMovable;
        MovingBlocks.MovingBlockSetAdded += OnSetAdded;
        MovingBlocks.MovingBlockSetRemoved += OnSetRemoved;
        MovingBlocks.EntityAdded += OnEntityAdded;
        GameHooks.BeforeSimulation += OnBeforeSimulation;
        GameHooks.AfterSimulation += OnAfterSimulation;
        GameHooks.ProjectLifecycle += OnProjectLifecycle;
        GameHooks.AllowSave += OnAllowSave;
    }

    public void Unload()
    {
        if (!_loaded) return;
        _loaded = false;
        MovingBlocks.IsBlockMovable -= IsMovable;
        MovingBlocks.MovingBlockSetAdded -= OnSetAdded;
        MovingBlocks.MovingBlockSetRemoved -= OnSetRemoved;
        MovingBlocks.EntityAdded -= OnEntityAdded;
        GameHooks.BeforeSimulation -= OnBeforeSimulation;
        GameHooks.AfterSimulation -= OnAfterSimulation;
        GameHooks.ProjectLifecycle -= OnProjectLifecycle;
        GameHooks.AllowSave -= OnAllowSave;
        _saveQueue.Clear();
        if (_entries.Count == 0) return;
        for (int i = 0; i < _entries.Count; ++i)
        {
            CarryEntry entry = _entries[i];
            if (!DropRemaining(entry, "Mod unload"))
                Console.Error.WriteLine("[BetterDispenser] Mod unload left carried dispenser items in memory because the world could not accept them.");
        }
        _entries.Clear();
    }

    private static BlockMovableDecision IsMovable(int value, int pistonFace, int y, out bool isEnd)
    {
        isEnd = false;
        return (value & 0x3FF) == BlockDispenser ? BlockMovableDecision.Allow : BlockMovableDecision.Default;
    }

    private static int ToCell(float coordinate) => (int)MathF.Floor(MathF.Round(coordinate));

    private void OnSetAdded(MovingBlockSetEventArgs args)
    {
        _isAuthority = args.IsAuthority;
        // Moving block set events also fire on network clients for replicated
        // sets; only the authority world carries authoritative inventories.
        if (!args.IsAuthority) return;
        // SubsystemMovingBlocks.Load recreates persisted sets before entities
        // exist. Their carried inventories come from the world sidecar on the
        // first simulation step, not from source cells at a mid-move position.
        if (!_simulationStarted) return;
        int originX = ToCell(args.X);
        int originY = ToCell(args.Y);
        int originZ = ToCell(args.Z);
        long now = Environment.TickCount64;
        for (int i = 0; i < args.Blocks.Count; ++i)
        {
            MovingBlock block = args.Blocks[i];
            if ((block.Value & 0x3FF) != BlockDispenser) continue;
            int sourceX = originX + block.OffsetX;
            int sourceY = originY + block.OffsetY;
            int sourceZ = originZ + block.OffsetZ;
            if (!BlockEntities.TryGet(sourceX, sourceY, sourceZ, out BlockEntityInfo info) || info.Inventory is not { } inventory)
            {
                Console.Error.WriteLine(
                    $"[BetterDispenser] Moved dispenser at ({sourceX},{sourceY},{sourceZ}) has no accessible inventory; its stock drop path is kept.");
                continue;
            }
            var entry = new CarryEntry
            {
                Token = args.Token,
                OffsetX = block.OffsetX,
                OffsetY = block.OffsetY,
                OffsetZ = block.OffsetZ,
                SourceX = sourceX,
                SourceY = sourceY,
                SourceZ = sourceZ,
                ComponentType = info.ComponentTypeToken,
                State = CarryState.WaitingForStop,
                CreatedAtMs = now
            };
            int slots = inventory.SlotsCount;
            for (int slot = 0; slot < slots; ++slot)
            {
                int value = inventory.GetSlotValue(slot);
                int count = inventory.GetSlotCount(slot);
                if (value == 0 || count <= 0) continue;
                int removed = inventory.RemoveSlotItems(slot, count);
                if (removed != count)
                {
                    Console.Error.WriteLine(
                        $"[BetterDispenser] Removing slot {slot} from dispenser at ({sourceX},{sourceY},{sourceZ}) returned {removed} of {count} items; remaining items stay on the stock drop path.");
                }
                if (removed > 0)
                    entry.Slots.Add(new CarriedSlot { Slot = slot, Value = value, Count = removed });
            }
            if (entry.Slots.Count == 0) continue;
            _entries.Add(entry);
        }
    }

    private void OnSetRemoved(MovingBlockSetEventArgs args)
    {
        _isAuthority = args.IsAuthority;
        if (!args.IsAuthority) return;
        int originX = ToCell(args.X);
        int originY = ToCell(args.Y);
        int originZ = ToCell(args.Z);
        for (int i = 0; i < _entries.Count; ++i)
        {
            CarryEntry entry = _entries[i];
            if (entry.State != CarryState.WaitingForStop || entry.Token != args.Token) continue;
            entry.TargetX = originX + entry.OffsetX;
            entry.TargetY = originY + entry.OffsetY;
            entry.TargetZ = originZ + entry.OffsetZ;
            entry.State = CarryState.WaitingForEntity;
            entry.CreatedAtMs = Environment.TickCount64;
        }
    }

    private void OnEntityAdded(EntityEventArgs args)
    {
        _isAuthority = args.IsAuthority;
        if (!args.IsAuthority || !args.HasBlockEntity) return;
        BlockEntityInfo blockEntity = args.BlockEntity;
        if (blockEntity.Inventory is not { } inventory) return;
        for (int i = 0; i < _entries.Count; ++i)
        {
            CarryEntry entry = _entries[i];
            if (entry.State != CarryState.WaitingForEntity) continue;
            if (entry.TargetX != blockEntity.X || entry.TargetY != blockEntity.Y || entry.TargetZ != blockEntity.Z) continue;
            if (entry.ComponentType != 0 && entry.ComponentType != blockEntity.ComponentTypeToken) continue;
            RestoreInto(entry, inventory);
            if (HasItems(entry))
            {
                entry.State = CarryState.Dropping;
                DropRemaining(entry, "destination restore");
            }
            if (!HasItems(entry)) _entries.RemoveAt(i);
            return;
        }
    }

    private bool OnBeforeSimulation(uint index, float delta)
    {
        if (!_sidecarLoaded)
        {
            _sidecarLoaded = true;
            if (_isAuthority) LoadPersistedEntries();
        }
        _simulationStarted = true;
        return true;
    }

    private static bool HasItems(CarryEntry entry)
    {
        for (int i = 0; i < entry.Slots.Count; ++i)
            if (entry.Slots[i].Count > 0) return true;
        return false;
    }

    private static void RestoreInto(CarryEntry entry, Game.IInventory inventory)
    {
        int destinations = inventory.SlotsCount;
        for (int i = 0; i < entry.Slots.Count; ++i)
        {
            CarriedSlot saved = entry.Slots[i];
            if (saved.Count <= 0) continue;
            if (saved.Slot < 0 || saved.Slot >= destinations)
            {
                Console.Error.WriteLine(
                    $"[BetterDispenser] Destination dispenser has no slot {saved.Slot}; {saved.Count} items will be returned to the world.");
                continue;
            }
            if (inventory.GetSlotCount(saved.Slot) != 0) continue;
            try
            {
                inventory.AddSlotItems(saved.Slot, saved.Value, saved.Count);
                if (inventory.GetSlotValue(saved.Slot) == saved.Value && inventory.GetSlotCount(saved.Slot) == saved.Count)
                {
                    saved.Value = 0;
                    saved.Count = 0;
                }
                else
                {
                    Console.Error.WriteLine(
                        $"[BetterDispenser] Destination slot {saved.Slot} did not accept the carried stack exactly; the stack will be returned to the world.");
                }
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"[BetterDispenser] Restoring slot {saved.Slot} failed: {error.Message}");
            }
        }
    }

    private static bool DropRemaining(CarryEntry entry, string reason)
    {
        bool complete = true;
        for (int i = 0; i < entry.Slots.Count; ++i)
        {
            CarriedSlot slot = entry.Slots[i];
            if (slot.Count <= 0) continue;
            try
            {
                Pickables.Add(slot.Value, slot.Count, entry.SourceX + 0.5f, entry.SourceY + 0.5f, entry.SourceZ + 0.5f);
                slot.Value = 0;
                slot.Count = 0;
            }
            catch (Exception error)
            {
                complete = false;
                Console.Error.WriteLine(
                    $"[BetterDispenser] Returning carried slot {slot.Slot} ({slot.Value} x{slot.Count}) to ({entry.SourceX},{entry.SourceY},{entry.SourceZ}) failed ({reason}): {error.Message}");
            }
        }
        return complete;
    }

    private void OnAfterSimulation(uint index, float delta)
    {
        if (_entries.Count == 0) return;
        long now = Environment.TickCount64;
        if (now - _lastSweepMs < SweepIntervalMs) return;
        _lastSweepMs = now;
        Sweep(now);
    }

    private void Sweep(long now)
    {
        for (int i = _entries.Count - 1; i >= 0; --i)
        {
            CarryEntry entry = _entries[i];
            if (entry.State != CarryState.Dropping && now - entry.CreatedAtMs >= StaleTimeoutMs)
            {
                if (!entry.TimeoutReported)
                {
                    entry.TimeoutReported = true;
                    Console.Error.WriteLine(
                        $"[BetterDispenser] Timed out waiting for a moved dispenser at ({entry.TargetX},{entry.TargetY},{entry.TargetZ}); returning carried items to the source cell.");
                }
                entry.State = CarryState.Dropping;
            }
            if (entry.State == CarryState.Dropping)
            {
                DropRemaining(entry, "timeout/retry");
                if (!HasItems(entry)) _entries.RemoveAt(i);
            }
        }
    }

    private void OnProjectLifecycle(ProjectPhase phase)
    {
        switch (phase)
        {
        case ProjectPhase.BeforeSave:
            PrepareSaveSnapshot();
            break;
        case ProjectPhase.FinishSave:
            CommitSaveSnapshot();
            break;
        case ProjectPhase.FailSave:
            DiscardSaveSnapshot();
            break;
        case ProjectPhase.BeforeDispose:
            DiscardSaveSnapshot();
            _saveQueue.Clear();
            // Saved state is carried by Project.xml plus the committed sidecar;
            // unsaved in-memory carries cannot be written while the project is
            // being disposed. Never touch the disposed project's subsystems.
            _entries.Clear();
            _sidecarLoaded = false;
            _simulationStarted = false;
            _isAuthority = false;
            break;
        }
    }

    /* A new GameManager.SaveProject builds its ProjectData snapshot before it
     * waits for the previous writer. BeforeSave can therefore queue a newer
     * snapshot while an older submitted save has not delivered FinishSave yet;
     * FinishSave always owns the oldest staged record, FailSave retires the
     * oldest staged record that was not committed. */
    private void PrepareSaveSnapshot()
    {
        for (int i = _saveQueue.Count - 1; i >= 0; --i)
            if (!_saveQueue[i].Staged) _saveQueue.RemoveAt(i);
        var record = new SaveRecord { Authority = _isAuthority };
        _saveQueue.Add(record);
        if (_entries.Count == 0) return;
        if (!_isAuthority)
        {
            record.Error = "carried dispenser entries exist without world authority";
            return;
        }
        try
        {
            bool needsActiveSets = false;
            for (int i = 0; i < _entries.Count; ++i)
            {
                if (HasItems(_entries[i]) && _entries[i].State == CarryState.WaitingForStop)
                {
                    needsActiveSets = true;
                    break;
                }
            }
            MovingBlockSetEventArgs[] active = needsActiveSets ? MovingBlocks.GetActiveSets() : Array.Empty<MovingBlockSetEventArgs>();
            var snapshot = new List<CarryEntry>();
            for (int i = 0; i < _entries.Count; ++i)
            {
                CarryEntry entry = _entries[i];
                if (!HasItems(entry)) continue;
                CarryEntry copy = CloneEntry(entry);
                if (entry.State == CarryState.WaitingForStop)
                {
                    MovingBlockSetEventArgs? set = FindActiveSetByToken(active, entry.Token);
                    if (set == null)
                    {
                        throw new InvalidOperationException(
                            $"Carried dispenser at ({entry.SourceX},{entry.SourceY},{entry.SourceZ}) belongs to moving block set token {entry.Token}, but that set is not active when the save snapshot is built.");
                    }
                    copy.SetX = set.X;
                    copy.SetY = set.Y;
                    copy.SetZ = set.Z;
                    copy.SetTargetX = set.TargetX;
                    copy.SetTargetY = set.TargetY;
                    copy.SetTargetZ = set.TargetZ;
                    copy.SetBlockHash = ComputeBlockHash(set.Blocks);
                }
                snapshot.Add(copy);
            }
            record.Entries = snapshot.Count > 0 ? snapshot : null;
        }
        catch (Exception error)
        {
            record.Error = error.Message;
            record.Entries = null;
            Console.Error.WriteLine($"[BetterDispenser] Could not prepare carried dispenser data for saving: {error.Message}");
        }
    }

    private bool OnAllowSave()
    {
        SaveRecord? record = null;
        for (int i = _saveQueue.Count - 1; i >= 0; --i)
        {
            if (!_saveQueue[i].Staged)
            {
                record = _saveQueue[i];
                break;
            }
        }
        if (record == null)
        {
            if (HasAnyCarriedItems())
            {
                Console.Error.WriteLine(
                    "[BetterDispenser] Save refused: carried dispenser items are pending but no BeforeSave record exists.");
                return false;
            }
            return true;
        }
        if (record.Error != null)
        {
            _saveQueue.Remove(record);
            Console.Error.WriteLine($"[BetterDispenser] Save refused: carried dispenser data could not be prepared ({record.Error}).");
            return false;
        }
        if (!record.Authority)
        {
            record.Staged = true;
            return true;
        }
        if (record.Entries == null || record.Entries.Count == 0)
        {
            try
            {
                record.Directory = ResolveWorldDirectory();
            }
            catch (Exception error)
            {
                // The save itself has no carried items; FinishSave will retry the
                // cleanup and report an error if stale data cannot be removed.
                Console.Error.WriteLine($"[BetterDispenser] Could not resolve the world directory while preparing save cleanup: {error.Message}");
            }
            record.Staged = true;
            return true;
        }
        try
        {
            string directory = ResolveWorldDirectory();
            record.Directory = directory;
            record.PendingPath = Path.Combine(directory, PendingFileName);
            WriteAtomic(record.PendingPath, BuildCarryDocument(null, record.Entries).ToString(SaveOptions.None));
        }
        catch (Exception error)
        {
            _saveQueue.Remove(record);
            Console.Error.WriteLine($"[BetterDispenser] Save refused: could not stage carried dispenser data: {error.Message}");
            return false;
        }
        record.Staged = true;
        return true;
    }

    private SaveRecord? TakeOldestStaged()
    {
        for (int i = 0; i < _saveQueue.Count; ++i)
        {
            if (!_saveQueue[i].Staged) continue;
            SaveRecord record = _saveQueue[i];
            _saveQueue.RemoveAt(i);
            return record;
        }
        return null;
    }

    private void CommitSaveSnapshot()
    {
        SaveRecord? record = TakeOldestStaged();
        if (record == null) return;
        if (!record.Authority) return;
        try
        {
            string directory = record.Directory ?? ResolveWorldDirectory();
            string pendingPath = record.PendingPath ?? Path.Combine(directory, PendingFileName);
            string committedPath = Path.Combine(directory, SidecarFileName);
            if (record.Entries != null && record.Entries.Count > 0)
            {
                string projectPath = Path.Combine(directory, "Project.xml");
                string projectHash = ComputeFileSha256(projectPath);
                WriteAtomic(committedPath, BuildCarryDocument(projectHash, record.Entries).ToString(SaveOptions.None));
                DeleteIfExists(pendingPath, "save completed");
            }
            else
            {
                DeleteIfExists(pendingPath, "save completed without carried items");
                DeleteIfExists(committedPath, "save completed without carried items");
            }
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(
                $"[BetterDispenser] The world was saved, but writing the carried dispenser sidecar failed: {error.Message}. Items carried across an unfinished piston move cannot be restored from this save.");
        }
    }

    private void DiscardSaveSnapshot()
    {
        SaveRecord? record = TakeOldestStaged();
        if (record == null || !record.Authority) return;
        string? pendingPath = record.PendingPath;
        if (pendingPath == null && record.Directory != null)
            pendingPath = Path.Combine(record.Directory, PendingFileName);
        if (pendingPath != null) DeleteIfExists(pendingPath, "save was not committed");
    }

    private bool HasAnyCarriedItems()
    {
        for (int i = 0; i < _entries.Count; ++i)
            if (HasItems(_entries[i])) return true;
        return false;
    }

    private static string ResolveWorldDirectory()
    {
        string directory = GameControls.WorldDirectory();
        if (!Path.IsPathFullyQualified(directory))
            throw new InvalidDataException($"The game resolved a non-absolute world directory '{directory}'.");
        return Path.GetFullPath(directory);
    }

    private static CarryEntry CloneEntry(CarryEntry source)
    {
        var copy = new CarryEntry
        {
            Token = source.Token,
            OffsetX = source.OffsetX,
            OffsetY = source.OffsetY,
            OffsetZ = source.OffsetZ,
            SourceX = source.SourceX,
            SourceY = source.SourceY,
            SourceZ = source.SourceZ,
            TargetX = source.TargetX,
            TargetY = source.TargetY,
            TargetZ = source.TargetZ,
            ComponentType = source.ComponentType,
            State = source.State,
            CreatedAtMs = source.CreatedAtMs,
            TimeoutReported = source.TimeoutReported,
            SetX = source.SetX,
            SetY = source.SetY,
            SetZ = source.SetZ,
            SetTargetX = source.SetTargetX,
            SetTargetY = source.SetTargetY,
            SetTargetZ = source.SetTargetZ,
            SetBlockHash = source.SetBlockHash
        };
        for (int i = 0; i < source.Slots.Count; ++i)
        {
            CarriedSlot slot = source.Slots[i];
            if (slot.Count > 0)
                copy.Slots.Add(new CarriedSlot { Slot = slot.Slot, Value = slot.Value, Count = slot.Count });
        }
        return copy;
    }

    private static MovingBlockSetEventArgs? FindActiveSetByToken(MovingBlockSetEventArgs[] active, ulong token)
    {
        for (int i = 0; i < active.Length; ++i)
            if (active[i].Token == token) return active[i];
        return null;
    }

    private static ulong ComputeBlockHash(IReadOnlyList<MovingBlock> blocks)
    {
        ulong hash = 14695981039346656037UL;
        MixHash(ref hash, blocks.Count);
        for (int i = 0; i < blocks.Count; ++i)
        {
            MovingBlock block = blocks[i];
            MixHash(ref hash, block.OffsetX);
            MixHash(ref hash, block.OffsetY);
            MixHash(ref hash, block.OffsetZ);
            MixHash(ref hash, block.Value);
        }
        return hash;
    }

    private static void MixHash(ref ulong hash, int value)
    {
        hash ^= (uint)value;
        hash *= 1099511628211UL;
        hash ^= hash >> 32;
    }

    private void LoadPersistedEntries()
    {
        List<CarryEntry> parsed;
        MovingBlockSetEventArgs[] active;
        try
        {
            string directory = ResolveWorldDirectory();
            string sidecarPath = Path.Combine(directory, SidecarFileName);
            DeleteIfExists(Path.Combine(directory, PendingFileName), "stale pending file was not committed");
            if (!File.Exists(sidecarPath)) return;
            string projectPath = Path.Combine(directory, "Project.xml");
            if (!File.Exists(projectPath))
                throw new FileNotFoundException("The world Project.xml is missing next to the carry sidecar.", projectPath);
            string actualHash = ComputeFileSha256(projectPath);
            XDocument document = XDocument.Parse(File.ReadAllText(sidecarPath, Encoding.UTF8));
            XElement root = document.Root ?? throw new FormatException("The carry sidecar has no root element.");
            if (root.Name != "BetterDispenserCarry")
                throw new FormatException($"Unexpected sidecar root '{root.Name}'.");
            int version = RequiredInt(root, "version");
            if (version != SidecarVersion)
                throw new FormatException($"Unsupported sidecar version {version}.");
            string savedHash = RequiredString(root, "projectSha256");
            if (!string.Equals(savedHash, actualHash, StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine(
                    $"[BetterDispenser] Ignoring carry sidecar {SidecarFileName}: its Project.xml hash does not match the loaded world.");
                return;
            }
            parsed = ParseCarryEntries(root);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"[BetterDispenser] Loading carried dispenser sidecar failed: {error.Message}");
            return;
        }
        if (parsed.Count == 0) return;
        bool needsActiveSets = false;
        for (int i = 0; i < parsed.Count; ++i)
            if (parsed[i].State == CarryState.WaitingForStop) { needsActiveSets = true; break; }
        try
        {
            active = needsActiveSets ? MovingBlocks.GetActiveSets() : Array.Empty<MovingBlockSetEventArgs>();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(
                $"[BetterDispenser] Could not read active moving block sets after loading the world: {error.Message}");
            active = Array.Empty<MovingBlockSetEventArgs>();
        }
        long now = Environment.TickCount64;
        var restored = new List<CarryEntry>();
        for (int i = 0; i < parsed.Count; ++i)
        {
            CarryEntry entry = parsed[i];
            if (entry.State == CarryState.WaitingForStop)
            {
                int matches = FindLoadedSet(active, entry, out MovingBlockSetEventArgs? set);
                if (matches != 1 || set == null)
                {
                    string reason = matches == 0 ? "no active moving block set matches" : $"{matches} active moving block sets match";
                    Console.Error.WriteLine(
                        $"[BetterDispenser] Persisted carried dispenser at ({entry.SourceX},{entry.SourceY},{entry.SourceZ}) could not be attached after reload ({reason}); returning its items to the source cell.");
                    entry.State = CarryState.Dropping;
                    DropRemaining(entry, "reload matching");
                    if (HasItems(entry)) restored.Add(entry);
                    continue;
                }
                entry.Token = set.Token;
                // A sidecar can be loaded on another platform where component
                // type tokens differ; the target cell is the moved dispenser.
                entry.ComponentType = 0;
                entry.CreatedAtMs = now;
                entry.TimeoutReported = false;
                restored.Add(entry);
            }
            else if (entry.State == CarryState.WaitingForEntity)
            {
                entry.ComponentType = 0;
                entry.CreatedAtMs = now;
                entry.TimeoutReported = false;
                restored.Add(entry);
            }
            else
            {
                entry.CreatedAtMs = now;
                DropRemaining(entry, "reload retry");
                if (HasItems(entry)) restored.Add(entry);
            }
        }
        _entries.AddRange(restored);
    }

    private static int FindLoadedSet(MovingBlockSetEventArgs[] active, CarryEntry saved, out MovingBlockSetEventArgs? match)
    {
        match = null;
        int matches = 0;
        for (int i = 0; i < active.Length; ++i)
        {
            MovingBlockSetEventArgs set = active[i];
            if (ComputeBlockHash(set.Blocks) != saved.SetBlockHash) continue;
            if (MathF.Abs(set.X - saved.SetX) > SetMatchTolerance ||
                MathF.Abs(set.Y - saved.SetY) > SetMatchTolerance ||
                MathF.Abs(set.Z - saved.SetZ) > SetMatchTolerance ||
                MathF.Abs(set.TargetX - saved.SetTargetX) > SetMatchTolerance ||
                MathF.Abs(set.TargetY - saved.SetTargetY) > SetMatchTolerance ||
                MathF.Abs(set.TargetZ - saved.SetTargetZ) > SetMatchTolerance) continue;
            match = set;
            ++matches;
        }
        return matches;
    }

    private static XElement BuildCarryDocument(string? projectSha256, List<CarryEntry> entries)
    {
        var root = new XElement("BetterDispenserCarry", new XAttribute("version", SidecarVersion));
        if (projectSha256 != null) root.Add(new XAttribute("projectSha256", projectSha256));
        for (int i = 0; i < entries.Count; ++i)
        {
            CarryEntry entry = entries[i];
            var element = new XElement("Entry",
                new XAttribute("state", entry.State.ToString()),
                new XAttribute("offsetX", entry.OffsetX.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("offsetY", entry.OffsetY.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("offsetZ", entry.OffsetZ.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("sourceX", entry.SourceX.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("sourceY", entry.SourceY.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("sourceZ", entry.SourceZ.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("targetX", entry.TargetX.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("targetY", entry.TargetY.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("targetZ", entry.TargetZ.ToString(CultureInfo.InvariantCulture)));
            if (entry.State == CarryState.WaitingForStop)
            {
                element.Add(
                    new XAttribute("setX", entry.SetX.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("setY", entry.SetY.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("setZ", entry.SetZ.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("setTargetX", entry.SetTargetX.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("setTargetY", entry.SetTargetY.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("setTargetZ", entry.SetTargetZ.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("setBlockHash", entry.SetBlockHash.ToString("X16", CultureInfo.InvariantCulture)));
            }
            var slots = new XElement("Slots");
            for (int j = 0; j < entry.Slots.Count; ++j)
            {
                CarriedSlot slot = entry.Slots[j];
                if (slot.Count <= 0) continue;
                slots.Add(new XElement("Slot",
                    new XAttribute("index", slot.Slot.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("value", slot.Value.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("count", slot.Count.ToString(CultureInfo.InvariantCulture))));
            }
            element.Add(slots);
            root.Add(element);
        }
        return root;
    }

    private static List<CarryEntry> ParseCarryEntries(XElement root)
    {
        var entries = new List<CarryEntry>();
        foreach (XElement element in root.Elements("Entry"))
        {
            CarryState state = Enum.TryParse<CarryState>(RequiredString(element, "state"), false, out CarryState parsedState) &&
                Enum.IsDefined(parsedState)
                ? parsedState
                : throw new FormatException($"Invalid carry state '{RequiredString(element, "state")}'.");
            var entry = new CarryEntry
            {
                State = state,
                OffsetX = RequiredInt(element, "offsetX"),
                OffsetY = RequiredInt(element, "offsetY"),
                OffsetZ = RequiredInt(element, "offsetZ"),
                SourceX = RequiredInt(element, "sourceX"),
                SourceY = RequiredInt(element, "sourceY"),
                SourceZ = RequiredInt(element, "sourceZ"),
                TargetX = RequiredInt(element, "targetX"),
                TargetY = RequiredInt(element, "targetY"),
                TargetZ = RequiredInt(element, "targetZ")
            };
            if (state == CarryState.WaitingForStop)
            {
                entry.SetX = RequiredFloat(element, "setX");
                entry.SetY = RequiredFloat(element, "setY");
                entry.SetZ = RequiredFloat(element, "setZ");
                entry.SetTargetX = RequiredFloat(element, "setTargetX");
                entry.SetTargetY = RequiredFloat(element, "setTargetY");
                entry.SetTargetZ = RequiredFloat(element, "setTargetZ");
                string hash = RequiredString(element, "setBlockHash");
                if (!ulong.TryParse(hash, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out entry.SetBlockHash))
                    throw new FormatException($"Invalid setBlockHash '{hash}'.");
            }
            XElement? slots = element.Element("Slots") ?? throw new FormatException("A carry entry has no Slots element.");
            foreach (XElement slotElement in slots.Elements("Slot"))
            {
                int slot = RequiredInt(slotElement, "index");
                int value = RequiredInt(slotElement, "value");
                int count = RequiredInt(slotElement, "count");
                if (slot < 0 || count <= 0)
                    throw new FormatException($"Invalid carried slot {slot} with count {count}.");
                entry.Slots.Add(new CarriedSlot { Slot = slot, Value = value, Count = count });
            }
            if (entry.Slots.Count > 0) entries.Add(entry);
        }
        return entries;
    }

    private static string RequiredString(XElement element, string name)
    {
        XAttribute? attribute = element.Attribute(name);
        if (attribute == null || string.IsNullOrEmpty(attribute.Value))
            throw new FormatException($"The carry sidecar is missing attribute '{name}'.");
        return attribute.Value;
    }

    private static int RequiredInt(XElement element, string name)
    {
        string text = RequiredString(element, name);
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            throw new FormatException($"Invalid integer attribute '{name}' = '{text}'.");
        return value;
    }

    private static float RequiredFloat(XElement element, string name)
    {
        string text = RequiredString(element, name);
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
            throw new FormatException($"Invalid float attribute '{name}' = '{text}'.");
        return value;
    }

    private static string ComputeFileSha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    private static void WriteAtomic(string path, string content)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(content);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        catch (Exception error)
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception cleanupError)
            {
                Console.Error.WriteLine($"[BetterDispenser] Could not remove temporary carry file {Path.GetFileName(temporary)}: {cleanupError.Message}");
            }
            Console.Error.WriteLine($"[BetterDispenser] Writing {Path.GetFileName(path)} failed: {error.Message}");
            throw;
        }
    }

    private static void DeleteIfExists(string path, string reason)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"[BetterDispenser] Could not remove {Path.GetFileName(path)} ({reason}): {error.Message}");
        }
    }
}
