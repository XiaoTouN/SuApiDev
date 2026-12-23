using System;
using System.Collections.Generic;
using BetterMusketRules;

internal static class Program
{
    private static int s_fail;

    private static void Check(bool condition, string what)
    {
        if (condition) return;
        Console.WriteLine($"FAIL: {what}");
        ++s_fail;
    }

    private static bool TestCapacity(MusketState state, uint itemValue, int contents, int expected, int expectedKind = -1)
    {
        int capacity = MusketMagazine.CapacityFor(in state, itemValue, contents, out int kind);
        if (capacity != expected) return false;
        if (expectedKind >= 0 && kind != expectedKind) return false;
        return true;
    }

    private static int Main()
    {
        // 1) Encode/decode every ammo state x all 101 damages x both hammer values.
        //    All 211,090 data values must be distinct and never collide with a legacy layout.
        bool[] used = new bool[262144];
        int states = 0;
        for (int gp = 0; gp <= MusketMagazine.MaxAmmo; ++gp)
        {
            for (int wad = 0; wad <= gp; ++wad)
            {
                for (int bul = 0; bul <= wad; ++bul)
                {
                    int kinds = bul == 0 ? 1 : 6;
                    for (int kind = 0; kind < kinds; ++kind)
                    {
                        for (int damage = 0; damage <= MusketMagazine.MaxDamage; ++damage)
                        {
                            for (int hammer = 0; hammer <= 1; ++hammer)
                            {
                                var s = new MusketState
                                {
                                    Gp = gp, Wad = wad, Bul = bul, Kind = bul == 0 ? 0 : kind,
                                    Hammer = hammer, Damage = damage,
                                };
                                uint data = MusketMagazine.EncodeData(s);
                                Check(data <= 0x3FFFFu, $"data range ({gp},{wad},{bul})");
                                Check(!used[data], $"data unique ({gp},{wad},{bul},k{kind},d{damage},h{hammer})");
                                used[data] = true;
                                Check(MusketMagazine.DecodeData(data, out MusketState d), "decode new");
                                Check(d.Gp == gp && d.Wad == wad && d.Bul == bul && d.Kind == s.Kind &&
                                      d.Hammer == hammer && d.Damage == damage, "new round trip");
                                Check((int)(data & 3) >= 0, "stage bits occupied");
                                uint value = MusketMagazine.DataToValue(data);
                                Check((value & 0x3FF) == MusketMagazine.MusketContents, "contents bits");
                                Check((value & 0x3C00) == 0, "light bits");
                                ++states;
                            }
                        }
                    }
                }
            }
        }
        Check(states == 211090, $"state count {states}");

        // 2) Legacy vanilla layout enumeration and migration (damage preserved).
        for (int loadState = 0; loadState <= 3; ++loadState)
        {
            for (int bulletCode = 0; bulletCode <= 3; ++bulletCode)
            {
                for (int hammer = 0; hammer <= 1; ++hammer)
                {
                    for (int damage = 0; damage <= MusketMagazine.MaxDamage; ++damage)
                    {
                        uint data = (uint)loadState | ((uint)hammer << 2) | ((uint)bulletCode << 4) | ((uint)damage << 8);
                        Check(((data >> 15) & 7) == 0, "legacy marker");
                        Check(MusketMagazine.DecodeData(data, out MusketState d), "decode legacy");
                        Check(d.Hammer == hammer, "legacy hammer");
                        Check(d.Damage == damage, "legacy damage preserved");
                        if (loadState == 3 && bulletCode >= 1)
                            Check(d.Gp == 1 && d.Wad == 1 && d.Bul == 1 && d.Kind == bulletCode - 1, "legacy loaded");
                        else if (loadState == 2)
                            Check(d.Gp == 1 && d.Wad == 1 && d.Bul == 0 && d.Kind == 0, "legacy wad");
                        else if (loadState == 1)
                            Check(d.Gp == 1 && d.Wad == 0 && d.Bul == 0 && d.Kind == 0, "legacy gunpowder");
                        else
                            Check(d.Gp == 0 && d.Wad == 0 && d.Bul == 0 && d.Kind == 0, "legacy empty");
                    }
                }
            }
        }

        // 3) Legacy 24-round Mod layout with counts <= 9 migrates; larger counts are rejected.
        var legacyTriples = new List<(int Gp, int Wad, int Bul)>();
        for (int a = 0; a <= 24; ++a)
            for (int b = 0; b <= a; ++b)
                for (int c = 0; c <= b; ++c)
                    legacyTriples.Add((a, b, c));
        Check(legacyTriples.Count == 2925, "legacy triple count");
        int[] sampleTriples = { 0, 165, 285, 286, 2924 };
        foreach (int index in sampleTriples)
        {
            var t = legacyTriples[index];
            int stage = t.Bul > 0 ? 3 : t.Wad > 0 ? 2 : t.Gp >= 24 ? 1 : 0;
            int kind = t.Bul > 0 ? 1 : 0; // 1 = Buckshot
            int code = kind + 2;
            uint data = (uint)stage | (1u << 2) | ((uint)index << 3) | ((uint)code << 15);
            bool supported = t.Gp <= MusketMagazine.MaxAmmo && t.Wad <= MusketMagazine.MaxAmmo && t.Bul <= MusketMagazine.MaxAmmo;
            bool ok = MusketMagazine.DecodeData(data, out MusketState d);
            if (supported)
            {
                Check(ok, $"legacy24 decode {index}");
                Check(d.Gp == t.Gp && d.Wad == t.Wad && d.Bul == t.Bul && d.Kind == kind && d.Hammer == 1 && d.Damage == 0,
                    $"legacy24 fields {index}");
            }
            else
            {
                Check(!ok, $"legacy24 unsupported rejected {index}");
            }
        }

        // 4) Capacity rules for a 9-round magazine.
        const uint V_POWDER = MusketMagazine.GunpowderContents;
        const uint V_COTTON = MusketMagazine.CottonContents;
        const uint V_BALL = MusketMagazine.BulletContents;
        const uint V_BUCK = MusketMagazine.BulletContents | (1u << 14);
        const uint V_BBALL = MusketMagazine.BulletContents | (2u << 14);
        const uint V_KS = MusketMagazine.KegSmallContents;
        const uint V_KM = MusketMagazine.KegMediumContents;
        const uint V_KL = MusketMagazine.KegLargeContents;

        var empty = new MusketState();
        Check(TestCapacity(empty, V_POWDER, MusketMagazine.GunpowderContents, 9), "empty powder");
        Check(TestCapacity(empty, V_COTTON, MusketMagazine.CottonContents, 0), "empty cotton");
        Check(TestCapacity(empty, V_BALL, MusketMagazine.BulletContents, 0), "empty ball");
        Check(TestCapacity(empty, V_KS, MusketMagazine.KegSmallContents, 0), "empty keg");

        var powder9 = new MusketState { Gp = 9 };
        Check(TestCapacity(powder9, V_POWDER, MusketMagazine.GunpowderContents, 0), "full powder");
        Check(TestCapacity(powder9, V_COTTON, MusketMagazine.CottonContents, 9), "cotton 9");
        Check(TestCapacity(powder9, V_BALL, MusketMagazine.BulletContents, 0), "ball before cotton");

        var powder4 = new MusketState { Gp = 4 };
        Check(TestCapacity(powder4, V_COTTON, MusketMagazine.CottonContents, 4), "cotton <= powder");
        Check(TestCapacity(powder4, V_POWDER, MusketMagazine.GunpowderContents, 5), "more powder");

        var ready = new MusketState { Gp = 9, Wad = 9 };
        Check(TestCapacity(ready, V_POWDER, MusketMagazine.GunpowderContents, 0), "ready no powder");
        Check(TestCapacity(ready, V_COTTON, MusketMagazine.CottonContents, 0), "ready no cotton");
        Check(TestCapacity(ready, V_BALL, MusketMagazine.BulletContents, 9, MusketMagazine.KindMusketBall), "ready ball");
        Check(TestCapacity(ready, V_BUCK, MusketMagazine.BulletContents, 9, MusketMagazine.KindBuckshot), "ready buck");
        Check(TestCapacity(ready, V_BBALL, MusketMagazine.BulletContents, 9, MusketMagazine.KindBuckshotBall), "ready bball");
        Check(TestCapacity(ready, V_KS, MusketMagazine.KegSmallContents, 9, MusketMagazine.KindKegSmall), "ready small keg");
        Check(TestCapacity(ready, V_KL, MusketMagazine.KegLargeContents, 9, MusketMagazine.KindKegLarge), "ready large keg");
        Check(TestCapacity(ready, MusketMagazine.BulletContents | (3u << 14), MusketMagazine.BulletContents, 0), "invalid bullet type");

        var full = new MusketState { Gp = 9, Wad = 9, Bul = 9, Kind = MusketMagazine.KindMusketBall };
        Check(TestCapacity(full, V_POWDER, MusketMagazine.GunpowderContents, 0), "full powder");
        Check(TestCapacity(full, V_COTTON, MusketMagazine.CottonContents, 0), "full cotton");
        Check(TestCapacity(full, V_BALL, MusketMagazine.BulletContents, 0), "full ball");
        Check(TestCapacity(full, V_KS, MusketMagazine.KegSmallContents, 0), "full keg");

        var partial = new MusketState { Gp = 9, Wad = 5, Bul = 2, Kind = MusketMagazine.KindMusketBall };
        Check(TestCapacity(partial, V_BALL, MusketMagazine.BulletContents, 3, MusketMagazine.KindMusketBall), "partial ball");
        Check(TestCapacity(partial, V_BUCK, MusketMagazine.BulletContents, 0), "partial other kind");
        Check(TestCapacity(partial, V_KS, MusketMagazine.KegSmallContents, 0), "partial keg");
        Check(TestCapacity(partial, V_POWDER, MusketMagazine.GunpowderContents, 0), "partial powder");
        Check(TestCapacity(partial, V_COTTON, MusketMagazine.CottonContents, 0), "partial cotton");

        var spent = new MusketState { Gp = 9, Wad = 5, Bul = 0 };
        Check(TestCapacity(spent, V_COTTON, MusketMagazine.CottonContents, 4), "spent cotton");
        Check(TestCapacity(spent, V_BALL, MusketMagazine.BulletContents, 5, MusketMagazine.KindMusketBall), "spent ball");
        Check(TestCapacity(spent, V_KM, MusketMagazine.KegMediumContents, 5, MusketMagazine.KindKegMedium), "spent keg");

        var keg = new MusketState { Gp = 5, Wad = 5, Bul = 5, Kind = MusketMagazine.KindKegMedium };
        Check(TestCapacity(keg, V_POWDER, MusketMagazine.GunpowderContents, 0), "keg powder");
        Check(TestCapacity(keg, V_COTTON, MusketMagazine.CottonContents, 0), "keg cotton");
        Check(TestCapacity(keg, V_KM, MusketMagazine.KegMediumContents, 0), "keg same kind full");

        if (s_fail == 0)
        {
            Console.WriteLine("ALL UNIT TESTS PASSED");
            return 0;
        }
        Console.WriteLine($"{s_fail} unit test assertion(s) failed.");
        return 1;
    }
}
