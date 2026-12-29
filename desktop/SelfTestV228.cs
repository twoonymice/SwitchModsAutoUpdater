using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace SwitchAutoUpdater
{
    // v2.2.8: offline tests for the shared skin index, the 7z header reader and Quick-Scan-only Link Sources dialogs.
    public static class SelfTestV228
    {
        // Small .7z fixture (encoded header, LZMA) with 3 files.
        const string SevenZFixture =
            "N3q8ryccAAQGBD73ixYAAAAAAAAjAAAAAAAAAAWoT+EBFbWIbNR3EkImjYhwMNCnXANW16zT5JG0ceqMz7YfnMiA3CXLaCvOP84TpUMd3h8Yja2RHV2RZIVUhNxrJfGGGlcg1ul31ynTvmJqAuTrh0HRHjyCEhZBkLUb00QuiOncDL8u0D/VK7r/Pt3us8c1QakPlzT0Gc7UPScQPOoEAj7p1h7fNa8o9IcTHv0CFcLBEmzoVG99ildgH2ifRKD5T55I5vWh6bH2ksUw/22tMxdthvnK2BB9BEl2d6ih/wGDdY29keXHZhCp9E4k5xWtnTj18E021+5jwz637V8N2kb4GPDrxS1cDEcIKIRcHpcPGwUxAklkzUUadcKNuLb48U7QV64T52ed5od+da2KtDVONK17OwekFjPyToPzp9mQKj9oMkjTrIHgpAp89KQi7Jd96DCu0vF4bvcSEvb1HglqRhGsDwU0IBjqpsVUVjxHtyNv/oP6ff18wjWL6DGNOO3io4L5SxgZ9hsADaV2UkYndevyionp/THaNzEBeTBrjLc26CJi0Kt4y/uo69XfFzn+/vWon6k4WSp3TJYbx4X74q89M/cU/ZrSxYO484KE9DRCw9urwzOq9QSlXF93Sc6RgJgM8uhlPZWugPsEWtM+gLokgQGNBF1NmlqIgUeiwHWI5fLtrKnRN64Oe7GRE6sUxglOKpp3Z1LWKhx6qMHknNMq/yHdl/iOObOI7i7wUlUX5aLPb1EDhrMv+iOJ2KRFpOncEslRh06RpCEGPXCtkujyh6GKg+/zeZpZ2FnblKSiS7sMap+p0r+bFISDfuXDjVgjCY9KMI+2Dlv8f8+42dC2+NCR46j3rO9mCBboddgSZo3d7qjm8xaZVmERYoM09RUGpWZLH0wouethh1bc4szncvHBLt1HMfsBGPiMQzYG3u0kcwuEmMlv7WuuxUvd6OFJAPtJS1O3WvodeBUVVjfkCfMHXixFa4APGP/t41QsMu/flGc3RbvwqPQiFiMNUBCcA1M+N9x5t3oCznJYJcGIga9PZvHPxzx6iPlvehAIqORoGx6utt2AYSitCeO3SHMLWQmadcE/k655FreSMzIOXSg4TmFxJzIyyYkSL5bv0YgKdRBlxQDwLihJoInUNus8G6VOFV8Hm/vNinGjLJBvhGMQPHb5wa7RRJkyPJ4WfuC/7NZ4eGYi4SsOfCGjiwrgdgHK4XlBpc5KXnpnxs9hYe6Qxv1iRO1dqU/oLJw4LilbVS0+BWhA0JQm0/7m0i5PqIMJilqyNbysGxVLFy+ZetoILwPrgZnbX81J2tN1xoXqCJubYRKfhB00yPN/S6O6xBiyvQL+fDqqA8dgcsV/56AbfSBiaKDmpvuces6MRdFb/TYufJC/Rpz4y8lA9h73WcLNm/UZyah/t/i3LRowhGdlnADq9dQoG1opZFL4nXjvJxYmAVNZ9OKdli6wTMFciHNPeyKpjZsoYoX4+365v2i0s21dcKf+9C0g8WgGkZa+qbIK/IEsWIAfyPPjxQZSlejGyhmIL+9Gvu2+foadZvBWk5+yOfeizgT+mWsu7cXgg/T0Tp4H4JTXXUVjA6WdWyN0JP7AA0TMH0bzlf4eNuUjTXQ4Sp5oUC6exTlZGGGoMqu4G32RdJPNgwNkAO1xBd0v+4+ToIlth25FWpCToWKOmQp1lSkmTkA4Qve115obC4SguMdVee6CQPn4OHpUHpkiv4Ftcameu/brfr1/O9XDHUVAXTstvIJaHa2ob0eRRKQjgRf70dFKT6WlUnVvy+mG90d9R7G2mwo5nuTbjSLAQdJnGkGVC665fb2wVnQ4oMl8UvD6bpf7hGHkPlu4oqETcxr8doZH7fugPaj52Rb0L/h817oE04yRJOFL6MsQ0HbTRhJ32a+40aWTl+nrP4yWfNz12djzxe7tWTl1NYOwrUzM2Xdery5IFJ/zpPFanease2WxwEsPl10xQ8aA9NIPi6hytK01APvtW5i2z+kHFWIyHugxasnccB8nM705nIP5Xjqqgg+Qz10S9w/rwz9lezRg6EcSbczoJYPc4oBYZgkYMpABNnSYzU4KPPfv+N4D8sMxgQTjtO8mum260HzPK0T0l7hCT3DofxkbH9M7ATvTZTUtBIpby2+s792Kr4g8uLse0ym67Qq8ZhTqB3m3kIuaD3w38WaLdukEprhj+hw8sSirqdi70Lec4HFFgkAhXyRxDBt132s9neZCg8HF5r7vazyiKNoZF5/l5zo8vFwNetElu3JX3Nd6Q/m2TEQhRLrbsNTlYLEGQaFMwUuy9F7zjOEaeZyJBIbi+1WhtNgmjfBUYoIm068J8IYIQtQYG7LQHApWZfSvXa1Bny6nEfn7lPR1HMPdV9HpzHBhknxIPxnap759M14mj0UVltZWszLJWHPp7Q1mFw1eWaGKPu33Hs+pbHiMRSzXn2DxX/e1R/YKKczTK8op+FQmjDVLNMreburJkkb6p0wFlzIEMMhlpsxQeVeDGeC0Qkoq6e3IgNvV2f+JtHYWU5NxJq31QPayjpfYPb4aya73s4QylFLtLiFxq/LTl65ESdJ1TiOlMWBDxvyIvrdqdp+x7lH7NaBmnqmF4J/quoZs11GfbXCIIjg1u801BwqmAmEByRfsdkb9tix7iM6M6LPlVovmUncClWtc8GOT18839lCnZpXyAzW55CGxfaOlaVACH7VJAa8iQkbJhKoWMHHPOEkoi7IQlZPxsh7fH6nerSXy2e3fjGW7wNIWLqo7mhaUGEIEIpw1IbJml5doT4aKetlf0vHFAGiR9pOKwYa5SK3l6R8zQzkicTPMYLN+0pyzksNjz9f9Chh/rvXc1XSp+VldKR4aGiamuaKv0ee+e/sT9TCfi7g9XxSuQA1X9u+js0LcosmW3CsjC/jwu98JQQuJzWSON/6pnGOIOBF/5RamZIKJIUHjgdC1XPxad1qXoYUg2jHuZIydTLBjj7EWNOn2t+MOKnXF52TCWhxQGxUUEaww9QsbI7utvnoO1yfeq180EiXCSoO/sEm7QPQdOk7NJklu1c0Y8ju97/ea6cBqb3zhDYad+W5Yxgo3NB7/1EyL1xxlp8dI9vtrZtIJXtGG5hc1iOiC3wNQ3uBEdZVfaknygabWhlGcvCISEpgmabKlAKDDGeyjXFxdA0ZThLGc4jqcPTRpNkJCgBhCIudb4RyeOJpVe9b/6ePKmthTQBjoIuhH2OBy077O3TcGCnTVcHYP6lSYvbucwsOo7VzVpID444lzB+8RWOcjaT327OmI/rKNycMCP4hx5Lbd0VHzeTNrD1alhJQC7nMckfHoM/kZROrH3bD1/1OLHO/beliKcJZGdZuacQyF46VRA6CCBO2phzryGIGGHjNtLy+lvwUidMkOKMYGJnIVEMx862KTpcUkEi00vnPn6WyS6nKGEAd3p6r3/42JlnwCQ0W4QADGYQSXaZuuWXSz5+/ptef/bVBG7IkXkVanYK+HweVZ1oinI+ad6fqJFVCme+/XF8r9n5xV3s2RGBCNJug9+hcuF4gTv/+n2+cGV+bJj/ltrUR+UzPSWUBPr/cFbETkvZA9e2ajRUfJFEjweMNIb20EN9isFrT9v52Cho/M1p6HwrUJQhlv6+YvV2lrYND3nxiOHNKWZgk82fl1YmwzHyQrTWhIh/AjP25KpaigCyUWlc1PtCWPi94vW4mAYb1ebMaa//0hIRQvWc/x2eeaaMFfVIBjvpF8dCJqBUJJxtT4DyNLi/3JZMj7TlWUxjVjdDhYp2C0QsD0HAM1grkEdUamW9zZnxHq+FIJa88eYkOBgGhwfhn/3UWelCaRsQIQAO3Tbf0kFVhiA7NwhCi16BiXV0yyRKLQ15AiTpRFBIKobmSJTRsIM0dEyEPx+ZNh7NaydEQi2m8rvgEKLzj8KFLNF/EuHXLeiRPtBJN6W7Es8iuc9sT5Wscy+tsicoJCFCj+EN0IqzQfeZsZBHfdLk6qmIfs5uxHubi8geutKVVJ1J52Z1gBbN7yPT7x8aRtJUDCnI0W3ELcOgaMU8gy2Hrq5NlQgqIfe6x+UP/NFPruLzkv/DR9Hs/JLNCL7XYGHim4wRYcXjFesUvN0QZyQ/JrKEYxl79D2glMG4zLsYafGOU0ilY8BrPWNYqzX3el0i6GbdEdRAj0588QKwMITUHZSbRVP4w/EZ5mldb2awweuRFnbyJCHKxQ1tdhZzleOgGvnZpbyiStgFltBVV8+YAL2rClNHZVPTqQQOhsc1jMlcA6t/5Br6bp4FJN8rqrPq75MSoybN4XGWfuKq/wppNDIoORcSi+lhv6cgeDxzkl+uyvlw5gvuAH4WEo95zoSwluQ7KhIE/4MBsB+Noyx0h079bBCzu7J7gPHyLdBJfhg7DFCZAaQe8o4hOG7HvUbR3I0AuQRh7YL3JUb049cmECLxuEF+OgbufEY+KjPEgRbsGQsHsHp5vBRz3qaSC4daAxnZpw9PtcNyeaHzlGhA55nPWFuR7hiRQlv0yXH85MQWcwSA2dHN6tnKnZpMnwg7wUfmP+dt/+SUcMgtUH93xOb5Rl3j+AHOkFHaKAFu54pWBwI5H/4cyvirWOn9lXZytSfmnDcksXo3FgbnYagt77MNOJ8Cyc71Wv/pyKn0nrmv+PRc9yMH0mP9/xvbzjeOACuDkjE9s0g75rAx1Qe8vmZfuysnbWQnFDYsIwJ0qc6gMr5P/amNTSl+urYr+S1fWZjGvL4EgnN9rrq/mJGlAO1xdhNZrqzaJia+xKycUckDzaJTRuTCKx1WTVc6wXU8Xskm4/XdRky6sZ+chlmqEW4e/BrNUtkO11sCVTj3HS90UxKrKnTwfjSBCK4KiaZ+EyG2P0zYpbXwvw6SaIvq0kW8oyfwk0i7OPMea+fR34gv/nZ+1IRMoGifKRLaUXtsUohxUctuW0B3ggN90CcdLUAlChKvI5EQIvKPV/JzaGtvhaJMNu9CR4urbv+LgQGb+O+KzNqNk6vIAH3nPnBx2zfqHB9TqhlCtgkgzua3LNkB4papY6eooNYbUfxYzrLYMzGEEYPaoKQ+o4zdK/M3kNWOojg/syBgX3J726pN+YZeuk1W6RTWgccYG8nrkx9G7qu64zZNASoiakgpRsrIPVLW0JmzBsk70RKRdKgbMiKpq00VtBc+UuZN+1ciAG1Of10finZUJTVXXkibCn/3fvIxtLhhPRUQOC3j7W5iI+bymwDzw4z9UFvDWv0tT8bBRiUHs/SH6wguhNm2ZQVbq63LiSakrY8Tzi+49638S9zG2zN6IjSw/zbC0HTHk81hp3ZmsUcE0nYY/YVounTxX+LUSezywmpXSmQOQBFq0RHWl6tO7WM5EiX4URZ+n0vZrC7PEBWe6nXy8ahLlr/i48WnucLpTfHQ2Pb5bVZg7zjUg1QOuHgSR6xoWhFmqULhcCdtlzKTjEmTJagR6dilWxdULuKNiO42m6NDtbwAZNhQy/eyTm/y8q1fnQXV0LndQ06I3Nz4TzuOZHsGI87FYMxYeaWdgl/W1sRrcc3i2fdJzzzI3NeTH5YBkM4MfeDhE1gdOogB8ZicXkuaG4MY4djje6zfK3BplDV8a5ail7XR5FeesenXfBMXugDw0zZEUqfG/IsbF90/HSZTj35VfZ6L3Ne26X18x1TeIMjfcKP8p46mm5eP06A+ZSmwBaj6Co3JfB1ae9oaf6FQWHrIDSJgQbII/tf1Dlx8HLlAoYcIUO2eFWaNnboo8xkpNufgcd9kIsc2AbpUrKYYD532ljTHkDdt5r1eTK2w0O92pzO2nafS6WbmEP0NPAm9xenCOd6t+vf0pxnMEbkGLzslPn7uxw7Y2T8/7Wrbl8lPX4TEoaf8lYMOfkUHfnxYiRk56F0xILcUZEMrRD9t3UXxRcE5nslvD4xSkrllnogyKxS3I3o3bnr/0tw0IHTmgGPz3fEgU11iQoUQuVgelrUaIuA++flLdnpLMlqXLhaHe/BF0VEM0RyYRFV3zg+3BR/WVv5Z83/aTwTPGVgF3ZUZPukoRWkQeNLVDdB0bt/E2N42Si+do+Lo+THepcndfgm6XBKp4MoiKBNJnG3kZP83alLMay9xnA4QFhTDchwXQ5kPStZwBuNz1wMbhy1sidnJtV6kcAMdsN3owZZi1m2tIUHeV5Gof58DUe41KoK8QWjhPQZo/tJJDsfWmnT+UA2RHD2su0rOxDjKjKXQhU6vd0fdbggtvtjTIq+vpvqZ8dSzCSxLKHt/Vt0MdASGLCYv6NSNMOm6NLXZKf1/y0prikFqJmDBWLnwzDbuidFvI99vuT+GbnIS1QY/aHChMUSpt442yWjvIB+UrdaoHQFIKMFVYtbbK/+7NHnpGjQMhBQff1qcL8NFDZKANVpagYe/Fn9KP8wQjBOc7VlxORWpgZIqJuau/pe4mYPku1I5u3yki5SlBDN/7I6wYR8PMuJlDi1VaBgAUNXXhk7LDsbAsS2QqcGKxpLwVCVM6+M4R/82AsMo7d3isHrlHJ50rzv8IJ0Tr4LpFv00CAQG63JJ9d+d5H3c4+Iblg/GVpO5EabHEOt9CvLne2TUXOXVc/khWeqdpIr9tHAT00E1aYUOvuJ5ovycIdarjSg3+QpfmxketLotAdUeSOd3KW6aBvGn2jcWe678A1lI2RUFjmNLrpKsrgdsM3I2NDl8MMDdJLYrCn6HOT+RIgmvkGbpT6xK70VE99+3013E1vmi3oCGMllEi5YKa0Qn71z94QcrZmEmr3PLYTHeVF+2O/NwYJTSo+cVk3ZrlTXZFhJrWuHQfXvBpMqLbAHHAPBQpeGCUzOUWrNkJe/j4KMu4AlW4xQIJ3Dx232MhQdi1Dbte5wY2mjcCj6dSqHzKuOXEHRTO6A0P+fnM/NNDz6+s2VbgylQBhq0ltKb02hVEHFhOKIzK/we6/SvHQ+10JnZz1j9Ixug60WcqjqhlEHsByf5E7UBJpoUDhxrw993Up8V8rdF7L7YMmr7n7hzvQxTy5KqWUnedXNdyqkx/x+FOsLtgMbhs8DoNmbx5oMOR1NLzWY2s+YuOTAYWme4EuigOtptjoN9Q49S63TC1F3V4tzvyhV67CWeKN6FIQcALS7n+za8zPHKaKl/1HKOhk4cgd0glwx6KSPzw31/6tbs736ek+1fTWFei2k/8EeFEMNHxOwvwpsh0VQKeZtjTmqalSnyLlFqi3TM+Ehx1GO6UioWDre0H6UlvsYRAls2rb6pUJaZnz1JToVysh/dcI2GUPIulkPr3ipROXJ9TaaByQJzjlRExofbubzqcxEAkP+9pibLxcXsNHEfHKyh3q5+GXTjLP7jV+8nZOIIAf1Q9UlXptUilzDpnO+C2QmXiwtIywNTjhccg+SkuLA6REyRUquvpxioUcoGJoCJz6FvRvlwEtgB4jfZGcojZQnla0CmhpCgAAAIEzB64P1hf695ck0/6zcBaxUe6UVvJARPq4qm1OKbxV5FYvEPR5GWc2RtsiEjQomKLmL8wTig16aMy2S+5k71ipU8T4IrvCH9DbU0qzdykQe+xKuxvOQ+zvVYuzBlWYSwupEG/jUs6WwGgexPt5wHiU20NARBIUxobShtCS36snSn1Vs6RpCdoyJM6QQZZawTP54/xhLKPXOQQmMrsQhxhoZJebYU+R95cAZ7Wo+xszfvjLyxmW8mjqWV3CuZC8b4vanxrbkHTrxeWK8AAAABcGlboBCYDRAAcLAQABIwMBAQVdABAAAAyChgoBpBR5owAA";

        static string Rec(string id, string name)
        {
            return "{\"_idRow\":" + id + ",\"_sModelName\":\"Mod\",\"_sName\":\"" + name + "\",\"_aRootCategory\":{\"_sName\":\"Skins\"},\"_aSubCategory\":{\"_sName\":\"Meta Knight\",\"_sProfileUrl\":\"https://gamebanana.com/mods/cats/7543\"},\"_aSubmitter\":{\"_sName\":\"someone\"},\"_tsDateAdded\":1700000000,\"_tsDateModified\":1700000000}";
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v228_" + Guid.NewGuid().ToString("N"));
            var prevHttp = SourceRankerV2200.HttpHookForTest;
            var prevLists = SkinFileMatchV226.ListsHookForTest;
            var prevArc = ArchiveMatchV226.ListHookForTest;
            var prevRange = SkinIndexV228.RangeHookForTest;
            var prevScan = BulkLinkEngineV2125.ScanHookForTestV2200;
            var prevLookup = BulkLinkEngineV2125.LookupHookForTest;
            string prevRoot = SourceRankerV2200.RootOverride;
            string prevBase = Program.BaseDir;
            MainWindow w = null;
            try
            {
                Directory.CreateDirectory(tmp);
                Program.BaseDir = tmp;

                // ---- 7z header reader: start header + tail only, names and sizes ----
                byte[] fx = Convert.FromBase64String(SevenZFixture);
                string url7 = "https://example.invalid/fx.7z";
                int rangeCalls = 0; long bytesRead = 0;
                SkinIndexV228.RangeTotalsForTest[url7] = fx.Length;
                SkinIndexV228.RangeHookForTest = (u, from, len) =>
                {
                    rangeCalls++;
                    if (u != url7 || from < 0 || from >= fx.Length) return null;
                    int n = (int)Math.Min(len, fx.Length - from);
                    bytesRead += n;
                    var b = new byte[n]; Array.Copy(fx, from, b, 0, n); return b;
                };
                var z = SkinFileMatchV226.SevenZipListV228(url7, fx.Length);
                var zFiles = z == null ? new List<KeyValuePair<string, long>>() : z.Where(kv => kv.Value > 0 || !kv.Key.EndsWith("/")).ToList();
                bool zOk = z != null && z.Any(kv => kv.Key.EndsWith("c06/model.numdlb") && kv.Value == 1234)
                    && z.Any(kv => kv.Key.EndsWith("def_metaknight_001_col.nutexb") && kv.Value == 4321)
                    && z.Any(kv => kv.Key.EndsWith("info.toml") && kv.Value == 3);
                bool tempClean = Directory.GetFiles(Path.GetTempPath(), "sua_skin228_*.7z").Length == 0;
                SkinIndexV228.RangeHookForTest = prevRange;

                // ---- shared skin index: a warm run makes no index network calls ----
                string root = Path.Combine(tmp, "sd");
                string gk = Path.Combine(root, "ultimate", "mods", "galactaknightc06");
                foreach (var kv in SkinFixturesV227.GkLocal.Split('\n'))
                {
                    int t = kv.IndexOf('\t');
                    if (t <= 0 || kv.StartsWith("##FILE")) continue;
                    string p = Path.Combine(gk, kv.Substring(t + 1).Trim().Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    using (var fs = File.Create(p)) fs.SetLength(long.Parse(kv.Substring(0, t)));
                }
                SourceRankerV2200.RootOverride = root;
                SkinFileMatchV226.ListsHookForTest = null;
                ArchiveMatchV226.ListHookForTest = id => null;
                int httpCalls = 0;
                var raws = new Dictionary<string, string>();
                foreach (var id in new[] { "333956", "434162", "174496", "360169" })
                {
                    string src = id == "333956" ? SkinFixturesV227.Gb333956 : id == "434162" ? SkinFixturesV227.Gb434162 : id == "174496" ? SkinFixturesV227.Gb174496 : SkinFixturesV227.Gb360169;
                    raws[id] = string.Join("\n", src.Split('\n').Where(l => l.IndexOf('\t') > 0 && !l.StartsWith("##FILE")).Select(l => l.Substring(l.IndexOf('\t') + 1).Trim()).ToArray());
                }
                string category = "{\"_aRecords\":[" + string.Join(",", new[] { Rec("174496", "Morpho Knight"), Rec("360169", "Morpho Knight"), Rec("434162", "Galacta Knight (Smash Ultimate Style)"), Rec("333956", "Galacta Knight") }) + "]}";
                SourceRankerV2200.HttpHookForTest = u =>
                {
                    httpCalls++;
                    if (u.Contains("/Mod/Categories")) return "[{\"_idRow\":7543,\"_sName\":\"Meta Knight\"}]";
                    if (u.Contains("/Mod/Index") && u.Contains("Generic_Category]=7543") && !u.Contains("Generic_Name")) return u.Contains("_nPage=1") ? category : "{\"_aRecords\":[]}";
                    var pm = System.Text.RegularExpressions.Regex.Match(u, @"/Mod/(\d+)/ProfilePage");
                    if (pm.Success)
                    {
                        string id = pm.Groups[1].Value;
                        if (!raws.ContainsKey(id)) return "";
                        return "{\"_aFiles\":[{\"_idRow\":9" + id + ",\"_sFile\":\"skin" + id + ".zip\",\"_nFilesize\":1000,\"_sDownloadUrl\":\"https://example.invalid/" + id + ".zip\"}]}";
                    }
                    var fm = System.Text.RegularExpressions.Regex.Match(u, @"/File/9(\d+)/RawFileList");
                    if (fm.Success) { string v; return raws.TryGetValue(fm.Groups[1].Value, out v) ? v : ""; }
                    if (u.Contains("/ProfilePage")) return "";
                    return "{\"_aRecords\":[]}";
                };
                SkinIndexV228.ClearMemoryForTest();
                var gkRow = new ComponentRow { Component = "galactaknightc06", ModFolder = "galactaknightc06", IsCosmeticMod = true, SwitchPath = "ultimate/mods/galactaknightc06" };
                SkinIndexV228.NetworkCallsForTest = 0;
                var cold = SourceRankerV2200.Scan(SourceRankerV2200.Inspect(gkRow, true), true, 1, CancellationToken.None);
                int coldNet = SkinIndexV228.NetworkCallsForTest;
                var coldTop = cold.FirstOrDefault();
                int indexFiles = Directory.Exists(SkinIndexV228.Dir) ? Directory.GetFiles(SkinIndexV228.Dir).Length : 0;
                SkinIndexV228.ClearMemoryForTest();   // new session, index read from disk
                SkinIndexV228.NetworkCallsForTest = 0;
                var warm = SourceRankerV2200.Scan(SourceRankerV2200.Inspect(gkRow, true), true, 1, CancellationToken.None);
                int warmNet = SkinIndexV228.NetworkCallsForTest;
                var warmTop = warm.FirstOrDefault();
                // corrupt index is ignored and rebuilt
                foreach (var f in Directory.GetFiles(SkinIndexV228.Dir)) File.WriteAllText(f, "garbage");
                SkinIndexV228.ClearMemoryForTest();
                SkinIndexV228.NetworkCallsForTest = 0;
                var rebuilt = SourceRankerV2200.Scan(SourceRankerV2200.Inspect(gkRow, true), true, 1, CancellationToken.None);
                var rebuiltTop = rebuilt.FirstOrDefault();
                bool idxOk = coldNet > 0 && warmNet == 0 && indexFiles >= 2
                    && coldTop != null && coldTop.Gb.ModId == "333956" && warmTop != null && warmTop.Gb.ModId == "333956" && warmTop.Confidence == coldTop.Confidence
                    && rebuiltTop != null && rebuiltTop.Gb.ModId == "333956" && SkinIndexV228.NetworkCallsForTest > 0;

                // ---- Link Sources dialogs: opening runs only Quick Scan; Deep Scan Selected scans only checked mods ----
                SourceRankerV2200.HttpHookForTest = prevHttp;
                var calls = new List<string>();
                BulkLinkEngineV2125.LookupHookForTest = null;
                BulkLinkEngineV2125.ScanHookForTestV2200 = (r, mode, pg) =>
                {
                    lock (calls) calls.Add(mode + "|" + r.Component);
                    return new List<BulkCandV2200> { new BulkCandV2200 { Title = r.Component + " page", Confidence = 80, MatchType = mode, Url = "https://gamebanana.com/mods/2", Gb = new GbSearchCandidate { ModId = "2", Name = r.Component + " page", ProfileUrl = "https://gamebanana.com/mods/2" } } };
                };
                Func<string, ComponentRow> mk = name => new ComponentRow { Component = name, ModFolder = name, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + name };
                var rows = new List<ComponentRow> { mk("Dlg A 228"), mk("Dlg B 228"), mk("Dlg C 228") };
                w = new MainWindow(true);
                w.SetPageRowsForTestV1425(true, rows);
                var dlgAll = new BulkLinkSourcesDialogV2125(w, null, rows);
                dlgAll.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                var dlgCat = new BulkLinkSourcesDialogV2125(w, "Skins", rows);
                dlgCat.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                int openDeep = calls.Count(c => c.StartsWith(BulkLinkEngineV2125.Deep + "|"));
                int openQuick = calls.Count(c => c.StartsWith(BulkLinkEngineV2125.Quick + "|"));
                calls.Clear();
                var its = dlgAll.ItemsForTest;
                foreach (var it in its) it.Checked = it.ModName == "Dlg A 228" || it.ModName == "Dlg C 228";
                dlgAll.DeepScanSelectedV228();
                var deepRows = calls.Where(c => c.StartsWith(BulkLinkEngineV2125.Deep + "|")).Select(c => c.Substring(BulkLinkEngineV2125.Deep.Length + 1)).OrderBy(x => x).ToList();
                bool selOk = deepRows.Count == 2 && deepRows[0] == "Dlg A 228" && deepRows[1] == "Dlg C 228" && calls.Count == 2;
                bool dlgOk = openDeep == 0 && openQuick > 0 && selOk && its.Count == 3;
                try { dlgAll.Close(); } catch { }
                try { dlgCat.Close(); } catch { }

                check("197. v2.2.8: 7z header reader lists names and sizes from the start header and tail, shared skin index makes 0 network calls on a warm run (corrupt index rebuilt), Link Sources dialogs run no Deep Scan when opened and Deep Scan Selected scans only the checked mods",
                    zOk && tempClean && idxOk && dlgOk,
                    "7z=" + zOk + " (" + (z == null ? "null" : string.Join(",", z.Select(kv => kv.Key + ":" + kv.Value).ToArray())) + " ranges=" + rangeCalls + " bytes=" + bytesRead + "/" + fx.Length + ") tempClean=" + tempClean +
                    " index coldNet=" + coldNet + " warmNet=" + warmNet + " files=" + indexFiles + " cold=" + (coldTop == null ? "-" : coldTop.Gb.ModId + " " + coldTop.Confidence) + " warm=" + (warmTop == null ? "-" : warmTop.Gb.ModId + " " + warmTop.Confidence) + " rebuilt=" + (rebuiltTop == null ? "-" : rebuiltTop.Gb.ModId) +
                    " dialog openDeep=" + openDeep + " openQuick=" + openQuick + " items=" + its.Count + " selectedDeep=[" + string.Join(",", deepRows.ToArray()) + "]");
            }
            catch (Exception ex) { check("197. v2.2.8 skin index / 7z / Link Sources", false, ex.ToString()); }
            finally
            {
                SourceRankerV2200.HttpHookForTest = prevHttp;
                SkinFileMatchV226.ListsHookForTest = prevLists;
                ArchiveMatchV226.ListHookForTest = prevArc;
                SkinIndexV228.RangeHookForTest = prevRange;
                BulkLinkEngineV2125.ScanHookForTestV2200 = prevScan;
                BulkLinkEngineV2125.LookupHookForTest = prevLookup;
                SourceRankerV2200.RootOverride = prevRoot;
                Program.BaseDir = prevBase;
                SkinIndexV228.ClearMemoryForTest();
                if (w != null) try { w.Close(); } catch { }
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
