// v2.2.25: lean offline self-tests for shared GameBanana & GitHub mod-matching DB,
// local learning, opt-in anonymous sharing, and corrupt-file safety.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2225ModDb
    {
        static byte[] GzipUtf8(string text)
        {
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionMode.Compress, true))
                {
                    byte[] b = Encoding.UTF8.GetBytes(text);
                    gz.Write(b, 0, b.Length);
                }
                return ms.ToArray();
            }
        }

        static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                var sb = new StringBuilder(64);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public static void Run(Action<string, bool, string> check)
        {
            var oldDir = ModMatchDbV2225.DirOverrideForTest;
            var oldEn = ModMatchDbV2225.ForceEnableForTest;
            var oldDl = ModMatchDbV2225.DownloadHookForTest;
            var oldSub = ModMatchDbV2225.SubmitHookForTest;
            var oldPrefs = UiPrefsV166.OverridePathForTest;
            var oldRoot = SourceRankerV2200.RootOverride;

            string tmp = Path.Combine(Path.GetTempPath(), "sma_v2225_moddb_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);

            try
            {
                ModMatchDbV2225.DirOverrideForTest = Path.Combine(tmp, "mod_db");
                ModMatchDbV2225.ForceEnableForTest = true;
                ModMatchDbV2225.DownloadHookForTest = url => null;
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");
                Directory.CreateDirectory(ModMatchDbV2225.DirOverrideForTest);

                // ---- Test 265: GameBanana DB first-priority hit (Quick & Deep), upload resolution, multi-mod fallback ----
                {
                    string modDir = Path.Combine(tmp, "RenamedLocalFolder");
                    Directory.CreateDirectory(Path.Combine(modDir, "fighter", "mario", "model"));
                    byte[] b1 = new byte[2048];
                    byte[] b2 = new byte[4096];
                    for (int i = 0; i < b1.Length; i++) b1[i] = (byte)((i * 17 + 3) & 0xFF);
                    for (int i = 0; i < b2.Length; i++) b2[i] = (byte)((i * 31 + 7) & 0xFF);
                    File.WriteAllBytes(Path.Combine(modDir, "fighter", "mario", "model", "a.nutexb"), b1);
                    File.WriteAllBytes(Path.Combine(modDir, "fighter", "mario", "model", "b.numdlb"), b2);
                    uint c1 = DeepFileMatchV2211.Crc32Bytes(b1, 0, b1.Length);
                    uint c2 = DeepFileMatchV2211.Crc32Bytes(b2, 0, b2.Length);

                    string dbTxt = "V\t1\t2027-01-02T09:00:00Z\t1\t1\t2\n"
                        + "M\t777001\tAwesome Mario Skin\tTestAuthor\n"
                        + "U\t0\t777001\t99001\tawesome_mario.zip\tMain\t2\n"
                        + "F\t" + c1.ToString("x8", CultureInfo.InvariantCulture) + "\t2048\t0\n"
                        + "F\t" + c2.ToString("x8", CultureInfo.InvariantCulture) + "\t4096\t0\n";
                    File.WriteAllBytes(Path.Combine(ModMatchDbV2225.DirOverrideForTest, "mod_match_db_v1.txt.gz"), GzipUtf8(dbTxt));
                    ModMatchDbV2225.ResetForTest();
                    UploadMatchV2218.ResetForTest();

                    var h = new ScanHintsV2200 { Folder = "RenamedLocalFolder", Dir = modDir, TreeV226 = new LocalModTreeV221(modDir) };
                    var quickHit = ModMatchDbV2225.TryMatchGameBanana(h, false, CancellationToken.None);
                    var deepHit = ModMatchDbV2225.TryMatchGameBanana(h, true, CancellationToken.None);
                    var upCached = UploadMatchV2218.CachedResult("RenamedLocalFolder", "777001");

                    // Now test multi-mod ambiguity (same files in 2 different mods -> must return null and fall back)
                    string ambTxt = "V\t1\t2027-01-02T09:00:00Z\t2\t2\t2\n"
                        + "M\t777001\tSkin A\tAuthA\n"
                        + "M\t777002\tPack B\tAuthB\n"
                        + "U\t0\t777001\t99001\tskin_a.zip\tMain\t2\n"
                        + "U\t1\t777002\t99002\tpack_b.zip\tPack\t2\n"
                        + "F\t" + c1.ToString("x8", CultureInfo.InvariantCulture) + "\t2048\t0,1\n"
                        + "F\t" + c2.ToString("x8", CultureInfo.InvariantCulture) + "\t4096\t0,1\n";
                    File.WriteAllBytes(Path.Combine(ModMatchDbV2225.DirOverrideForTest, "mod_match_db_v1.txt.gz"), GzipUtf8(ambTxt));
                    ModMatchDbV2225.ResetForTest();
                    var ambHit = ModMatchDbV2225.TryMatchGameBanana(h, false, CancellationToken.None);

                    bool ok = quickHit != null && quickHit.Gb.ModId == "777001" && quickHit.Confidence == 100
                        && deepHit != null && deepHit.Gb.ModId == "777001"
                        && upCached != null && upCached.Link != null && upCached.Link.Resolved && upCached.Link.FileId == "99001" && !upCached.Link.Ambiguous
                        && ambHit == null;
                    check("265. v2.2.25: Shared mod DB resolves Quick & Deep Scan hits + upload, and falls back on multi-mod ambiguity", ok,
                        ok ? "" : "quick=" + (quickHit != null ? quickHit.Gb.ModId : "null") + " amb=" + (ambHit != null ? ambHit.Gb.ModId : "null"));
                }

                // ---- Test 266: Local learning + opt-in defaults OFF + share payload privacy ----
                {
                    // Clear shared DB so only local learned entry can match
                    File.Delete(Path.Combine(ModMatchDbV2225.DirOverrideForTest, "mod_match_db_v1.txt.gz"));
                    ModMatchDbV2225.ResetForTest();

                    string secretFolder = Path.Combine(tmp, "EricsPrivateFolderName");
                    Directory.CreateDirectory(secretFolder);
                    byte[] d1 = new byte[3000];
                    for (int i = 0; i < d1.Length; i++) d1[i] = (byte)((i * 53 + 9) & 0xFF);
                    File.WriteAllBytes(Path.Combine(secretFolder, "unique_stage.lvd"), d1);

                    bool defaultOff = !ModMatchDbV2225.ShareOptIn;
                    string capturedJson = null;
                    ModMatchDbV2225.SubmitHookForTest = (url, body) => { capturedJson = body; };

                    var h = new ScanHintsV2200 { Folder = "EricsPrivateFolderName", Dir = secretFolder, TreeV226 = new LocalModTreeV221(secretFolder) };
                    var proven = new RankedCandidateV2200
                    {
                        Gb = new GbSearchCandidate { ModId = "888002", Name = "Learned Stage", Author = "StageMaker" },
                        Confidence = 100,
                        Hints = new List<string> { "1/1 files match (CRC32 verified) ✓" }
                    };

                    // With opt-in OFF: learns locally, submits NOTHING
                    ModMatchDbV2225.LearnFromDeepScan(h, proven);
                    bool noSendWhenOff = capturedJson == null;
                    var localHit = ModMatchDbV2225.TryMatchGameBanana(h, false, CancellationToken.None);

                    // With opt-in ON: submits ONLY modId + sigs, zero folder names/paths
                    ModMatchDbV2225.ShareOptIn = true;
                    ModMatchDbV2225.LearnFromDeepScan(h, proven);
                    bool sentClean = !string.IsNullOrEmpty(capturedJson)
                        && capturedJson.Contains("\"modId\":\"888002\"")
                        && !capturedJson.Contains("EricsPrivateFolderName")
                        && !capturedJson.Contains("unique_stage");

                    bool ok = defaultOff && noSendWhenOff && localHit != null && localHit.Gb.ModId == "888002" && sentClean;
                    check("266. v2.2.25: Local CRC learning works offline; community sharing defaults OFF and never sends folder names or paths", ok,
                        ok ? "" : "defOff=" + defaultOff + " noSend=" + noSendWhenOff + " local=" + (localHit != null) + " clean=" + sentClean);
                }

                // ---- Test 267: GitHub component SHA-256 lookup + corrupt DB safe fallback ----
                {
                    string sdRoot = Path.Combine(tmp, "sd");
                    Directory.CreateDirectory(Path.Combine(sdRoot, "switch", ".overlays"));
                    byte[] ovl = new byte[4096];
                    for (int i = 0; i < ovl.Length; i++) ovl[i] = (byte)((i * 19 + 5) & 0xFF);
                    File.WriteAllBytes(Path.Combine(sdRoot, "switch", ".overlays", "my_overlay.ovl"), ovl);
                    string sha = Sha256Hex(ovl);
                    uint crc = DeepFileMatchV2211.Crc32Bytes(ovl, 0, ovl.Length);

                    string ghTxt = "V\t1\t2027-01-02T09:00:00Z\t1\t1\t1\n"
                        + "R\t0\texample/TestOverlay\tv1.2.0\tmy_overlay.ovl\n"
                        + "F\t" + sha + "\t" + crc.ToString("x8", CultureInfo.InvariantCulture) + "\t4096\tmy_overlay.ovl\t0\n";
                    File.WriteAllBytes(Path.Combine(ModMatchDbV2225.DirOverrideForTest, "github_match_db_v1.txt.gz"), GzipUtf8(ghTxt));
                    ModMatchDbV2225.ResetForTest();
                    SourceRankerV2200.RootOverride = sdRoot;

                    var row = new ComponentRow { Component = "TestOverlay", SwitchPath = "/switch/.overlays/my_overlay.ovl" };
                    var ghHit = ModMatchDbV2225.TryMatchGitHub(row);

                    // Corrupt DB file must fail safely (no exception, returns null)
                    File.WriteAllBytes(Path.Combine(ModMatchDbV2225.DirOverrideForTest, "github_match_db_v1.txt.gz"), Encoding.UTF8.GetBytes("NOT_A_GZIP_FILE"));
                    ModMatchDbV2225.ResetForTest();
                    var corruptHit = ModMatchDbV2225.TryMatchGitHub(row);

                    bool ok = ghHit != null && ghHit.Repo == "example/TestOverlay" && ghHit.Tag == "v1.2.0" && ghHit.Sha256Verified && corruptHit == null;
                    check("267. v2.2.25: GitHub component DB identifies binary by SHA-256 and fails safely on corrupt cache", ok,
                        ok ? "" : "ghHit=" + (ghHit != null ? ghHit.Repo : "null") + " corrupt=" + (corruptHit != null));
                }
                // ---- Test 268: v2.2.26 endpoint config (HTTPS only, disable switch) + embedded offline snapshot ----
                {
                    string okUrl = ModMatchDbV2225.ParseEndpointConfigV2226("{ \"enabled\": true, \"submitUrl\": \"https://example.invalid/api/moddb/submit\" }");
                    string off = ModMatchDbV2225.ParseEndpointConfigV2226("{ \"enabled\": false, \"submitUrl\": \"https://example.invalid/api/moddb/submit\" }");
                    string http = ModMatchDbV2225.ParseEndpointConfigV2226("{ \"enabled\": true, \"submitUrl\": \"http://example.invalid/api/moddb/submit\" }");
                    byte[] gb = ModMatchDbSnapshotV2226.Gb();
                    byte[] gh = ModMatchDbSnapshotV2226.Gh();
                    bool gz = gb != null && gb.Length > 20 && gb[0] == 0x1f && gb[1] == 0x8b && gh != null && gh.Length > 20 && gh[0] == 0x1f && gh[1] == 0x8b;
                    bool ok = okUrl == "https://example.invalid/api/moddb/submit" && off == "" && http == "" && gz;
                    check("268. v2.2.26: collector endpoint config accepts only enabled HTTPS URLs, and the offline snapshot is embedded", ok,
                        ok ? "" : "url=" + okUrl + " off=" + off + " http=" + http + " gz=" + gz);
                }

            }
            catch (Exception ex)
            {
                check("265-267. v2.2.25: Shared mod DB self-tests", false, ex.Message);
            }
            finally
            {
                ModMatchDbV2225.DirOverrideForTest = oldDir;
                ModMatchDbV2225.ForceEnableForTest = oldEn;
                ModMatchDbV2225.DownloadHookForTest = oldDl;
                ModMatchDbV2225.SubmitHookForTest = oldSub;
                UiPrefsV166.OverridePathForTest = oldPrefs;
                SourceRankerV2200.RootOverride = oldRoot;
                ModMatchDbV2225.ResetForTest();
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
