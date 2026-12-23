#nullable enable
using System;

namespace BetterMusketRules;

/// <summary>Decoded musket state stored in a musket item's block value data bits.
/// Damage is the vanilla durability damage (0 = undamaged, 100 = almost broken).</summary>
public struct MusketState
{
    public int Gp;
    public int Wad;
    public int Bul;
    public int Kind;
    public int Hammer;
    public int Damage;
}

/// <summary>Pure musket rules ported from the original bettermusket
/// src/dllmain.cpp, repacked into the 18-bit item data layout for a 9-round
/// magazine that also keeps the vanilla 100-point durability:
///   bit2       = hammer (vanilla InProgress/Cancelled only touches bit2)
///   other 17   = payload index (ammo state x damage), avoiding all legacy layouts
/// The block's GetDamage/SetDamage are provided by the ItemDurability rule.</summary>
public static class MusketMagazine
{
    public const int MusketContents = 212;   // 0xD4
    public const int GunpowderContents = 109; // 0x6D
    public const int CottonContents = 205;    // 0xCD
    public const int BulletContents = 214;    // 0xD6
    public const int KegSmallContents = 105;
    public const int KegMediumContents = 106;
    public const int KegLargeContents = 107;

    public const int MaxAmmo = 9;
    public const int MaxDamage = 100;
    public const int KindMusketBall = 0;
    public const int KindBuckshot = 1;
    public const int KindBuckshotBall = 2;
    public const int KindKegSmall = 3;
    public const int KindKegMedium = 4;
    public const int KindKegLarge = 5;

    private const int LegacyTripleCount = 2925; // old 24-round layout: 24>=gp>=wad>=bul>=0
    private const int DamageCount = MaxDamage + 1; // 101 states 0..100
    private const int AmmoCount = 1045; // 55 triples with bul=0 + 165 triples with bul>0 x 6 kinds
    private const int StateCount = AmmoCount * DamageCount; // 105545
    private const int PayloadCount = 131072; // 17 bits

    private struct AmmoInfo
    {
        public byte Gp, Wad, Bul, Kind;
    }

    private static readonly byte[] LegacyGp = new byte[LegacyTripleCount];
    private static readonly byte[] LegacyWad = new byte[LegacyTripleCount];
    private static readonly byte[] LegacyBul = new byte[LegacyTripleCount];
    private static readonly AmmoInfo[] Ammo = new AmmoInfo[AmmoCount];
    private static readonly int[] AmmoRank = new int[10 * 10 * 10 * 6];
    private static readonly int[] PayloadToIndex = new int[PayloadCount];
    private static readonly int[] IndexToPayload = new int[StateCount];

    static MusketMagazine()
    {
        int index = 0;
        for (int a = 0; a <= 24; ++a)
            for (int b = 0; b <= a; ++b)
                for (int c = 0; c <= b; ++c)
                {
                    LegacyGp[index] = (byte)a;
                    LegacyWad[index] = (byte)b;
                    LegacyBul[index] = (byte)c;
                    ++index;
                }
        if (index != LegacyTripleCount)
            throw new InvalidOperationException($"Legacy triple table size {index} is invalid.");

        Array.Fill(AmmoRank, -1);
        int ammo = 0;
        for (int gp = 0; gp <= MaxAmmo; ++gp)
            for (int wad = 0; wad <= gp; ++wad)
                for (int bul = 0; bul <= wad; ++bul)
                {
                    int kinds = bul == 0 ? 1 : 6;
                    for (int kind = 0; kind < kinds; ++kind)
                    {
                        Ammo[ammo] = new AmmoInfo { Gp = (byte)gp, Wad = (byte)wad, Bul = (byte)bul, Kind = (byte)kind };
                        AmmoRank[AmmoKey(gp, wad, bul, kind)] = ammo;
                        ++ammo;
                    }
                }
        if (ammo != AmmoCount)
            throw new InvalidOperationException($"Ammo table size {ammo} does not match {AmmoCount}.");

        Array.Fill(PayloadToIndex, -1);
        int state = 0;
        for (uint payload = 0; payload < PayloadCount && state < StateCount; ++payload)
        {
            if (IsLegacyData(ComposeData(payload, 0))) continue;
            PayloadToIndex[payload] = state;
            IndexToPayload[state] = (int)payload;
            ++state;
        }
        if (state != StateCount)
            throw new InvalidOperationException($"Payload space {state} is smaller than {StateCount} states.");
    }

    private static int AmmoKey(int gp, int wad, int bul, int kind) =>
        (((gp * 10 + wad) * 10 + bul) * 6) + kind;

    private static int LegacyStage(int gp, int wad, int bul)
    {
        if (bul > 0) return 3;
        if (wad > 0) return 2;
        if (gp >= 24) return 1;
        return 0;
    }

    private static bool IsLegacyData(uint data)
    {
        uint code = (data >> 15) & 7u;
        if (code >= 2u)
        {
            int idx = (int)((data >> 3) & 0xFFFu);
            if (idx < LegacyTripleCount)
            {
                int gp = LegacyGp[idx], wad = LegacyWad[idx], bul = LegacyBul[idx];
                int kind = (int)code - 2;
                if ((data & 3u) == (uint)LegacyStage(gp, wad, bul) &&
                    ((bul == 0 && kind == 0) || (bul > 0 && kind <= KindKegLarge)))
                    return true;
            }
        }
        if ((data >> 15) == 0u)
        {
            uint bulletCode = (data >> 4) & 0xFu;
            uint damage = (data >> 8) & 0xFFu;
            if (bulletCode <= 3u && damage <= MaxDamage && ((data >> 3) & 1u) == 0u)
                return true;
        }
        return false;
    }

    private static uint ComposeData(uint payload, int hammer) =>
        (payload & 3u) | ((uint)(hammer & 1) << 2) | (((payload >> 2) & 0x7FFFu) << 3);

    private static uint ExtractPayload(uint data) =>
        (data & 3u) | ((data >> 1) & 0x1FFFCu);

    /// <summary>The vanilla UI stage hint derived from the decoded magazine counts.</summary>
    public static int DeriveStage(in MusketState state)
    {
        if (state.Bul > 0) return 3;
        if (state.Wad > 0) return 2;
        if (state.Gp >= MaxAmmo) return 1;
        return 0;
    }

    public static uint DataToValue(uint data) => (uint)MusketContents | ((data & 0x3FFFFu) << 14);

    /// <summary>Decodes the new 9-round layout, the legacy vanilla layout (preserving
    /// its damage), or a legacy 24-round layout whose counts fit in 9.</summary>
    public static bool DecodeData(uint data, out MusketState state)
    {
        state = default;
        int hammer = (int)((data >> 2) & 1u);
        uint code = (data >> 15) & 7u;
        if (code >= 2u)
        {
            int idx = (int)((data >> 3) & 0xFFFu);
            if (idx < LegacyTripleCount)
            {
                int gp = LegacyGp[idx], wad = LegacyWad[idx], bul = LegacyBul[idx];
                int kind = (int)code - 2;
                if ((data & 3u) == (uint)LegacyStage(gp, wad, bul) &&
                    ((bul == 0 && kind == 0) || (bul > 0 && kind <= KindKegLarge)))
                {
                    if (gp > MaxAmmo || wad > MaxAmmo || bul > MaxAmmo) return false;
                    state = new MusketState
                    {
                        Gp = gp, Wad = wad, Bul = bul, Kind = bul == 0 ? KindMusketBall : kind,
                        Hammer = hammer, Damage = 0,
                    };
                    return true;
                }
            }
        }
        if ((data >> 15) == 0u)
        {
            uint bulletCode = (data >> 4) & 0xFu;
            uint damage = (data >> 8) & 0xFFu;
            if (bulletCode <= 3u && damage <= MaxDamage && ((data >> 3) & 1u) == 0u)
            {
                int loadState = (int)(data & 3u);
                state = new MusketState { Hammer = hammer, Damage = (int)damage };
                if (loadState == 3 && bulletCode >= 1u && bulletCode <= 3u)
                {
                    state.Gp = 1; state.Wad = 1; state.Bul = 1; state.Kind = (int)bulletCode - 1;
                }
                else if (loadState == 2)
                {
                    state.Gp = 1; state.Wad = 1;
                }
                else if (loadState == 1)
                {
                    state.Gp = 1;
                }
                return true;
            }
        }
        uint payload = ExtractPayload(data);
        if (payload >= PayloadCount) return false;
        int index = PayloadToIndex[payload];
        if (index < 0) return false;
        int ammo = index / DamageCount;
        if (ammo >= AmmoCount) return false;
        AmmoInfo info = Ammo[ammo];
        state = new MusketState
        {
            Gp = info.Gp, Wad = info.Wad, Bul = info.Bul, Kind = info.Kind,
            Hammer = hammer, Damage = index % DamageCount,
        };
        return true;
    }

    public static uint EncodeData(MusketState input)
    {
        MusketState state = input;
        if (state.Gp < 0) state.Gp = 0;
        if (state.Gp > MaxAmmo) state.Gp = MaxAmmo;
        if (state.Wad < 0) state.Wad = 0;
        if (state.Wad > state.Gp) state.Wad = state.Gp;
        if (state.Bul < 0) state.Bul = 0;
        if (state.Bul > state.Wad) state.Bul = state.Wad;
        if (state.Bul == 0) state.Kind = KindMusketBall;
        if (state.Kind < KindMusketBall || state.Kind > KindKegLarge) state.Kind = KindMusketBall;
        if (state.Damage < 0) state.Damage = 0;
        if (state.Damage > MaxDamage) state.Damage = MaxDamage;
        int ammo = AmmoRank[AmmoKey(state.Gp, state.Wad, state.Bul, state.Kind)];
        if (ammo < 0) throw new InvalidOperationException(
            $"Musket state ({state.Gp},{state.Wad},{state.Bul},kind={state.Kind}) has no ammo index.");
        int index = ammo * DamageCount + state.Damage;
        uint payload = (uint)IndexToPayload[index];
        return ComposeData(payload, state.Hammer != 0 ? 1 : 0) & 0x3FFFFu;
    }

    /// <summary>Decodes a musket item block value; returns false for unsupported data.</summary>
    public static bool DecodeValue(int value, out MusketState state) =>
        DecodeData((uint)value >> 14, out state);

    public static bool IsAmmoItemContents(int contents) =>
        contents == GunpowderContents || contents == CottonContents || contents == BulletContents ||
        contents == KegSmallContents || contents == KegMediumContents || contents == KegLargeContents;

    public static bool IsKegContents(int contents) =>
        contents == KegSmallContents || contents == KegMediumContents || contents == KegLargeContents;

    public static int ItemKindFromValue(uint value, int contents)
    {
        if (contents == BulletContents)
        {
            uint data = value >> 14;
            uint type = data & 0xFu;
            return type <= KindBuckshotBall ? (int)type : -1;
        }
        if (contents == KegSmallContents) return KindKegSmall;
        if (contents == KegMediumContents) return KindKegMedium;
        if (contents == KegLargeContents) return KindKegLarge;
        return -1;
    }

    public static int KegContentsOfKind(int kind) => kind switch
    {
        KindKegSmall => KegSmallContents,
        KindKegMedium => KegMediumContents,
        KindKegLarge => KegLargeContents,
        _ => 0,
    };

    /// <summary>Returns how many incoming items the slot accepts (0 = does not accept).</summary>
    public static int CapacityFor(in MusketState state, uint itemValue, int contents, out int outKind)
    {
        outKind = -1;
        if (contents == GunpowderContents)
            return state.Wad == 0 && state.Bul == 0 && state.Gp < MaxAmmo ? MaxAmmo - state.Gp : 0;
        if (contents == CottonContents)
        {
            if (state.Bul != 0 || state.Wad >= state.Gp) return 0;
            int upper = state.Gp < MaxAmmo ? state.Gp : MaxAmmo;
            return upper > state.Wad ? upper - state.Wad : 0;
        }
        int kind = ItemKindFromValue(itemValue, contents);
        if (kind < 0) return 0;
        if (state.Bul >= state.Wad) return 0;
        if (state.Bul > 0 && state.Kind != kind) return 0;
        int limit = state.Wad < MaxAmmo ? state.Wad : MaxAmmo;
        if (limit <= state.Bul) return 0;
        outKind = kind;
        return limit - state.Bul;
    }
}
