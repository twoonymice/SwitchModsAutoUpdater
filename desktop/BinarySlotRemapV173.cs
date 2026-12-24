using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    // v1.7.3: full binary slot remapping. Replaces the v1.7.2 "warn and leave it"
    // behavior for raw .prc / .msbt files, and string-patches .nro / sound banks.
    //
    // .prc  - full parse + rebuild of the param container (magic "paracobn"):
    //         struct keys and Hash values that name the old slot are remapped
    //         through their Hash40 values, Str values through the text rewriter,
    //         and structs are re-sorted by key hash so binary-search lookups
    //         (nXX_index, ui_series_id_cXX, characall_label_cXX, ...) keep working.
    //         When the file contains a fighter_kind_<fighter> marker (ui_chara_db),
    //         only that fighter's entry subtree is touched.
    // .msbt - labels are renamed and the LBL1 hash buckets are rebuilt with the
    //         LMS label hash, so nam_chr1_03_<fighter> lookups land in the right
    //         bucket after the rename; TXT2 strings get same-length slot patches.
    // .nro / .nus3bank / .nus3audio / .sli - same-length ASCII/UTF-16 string
    //         literal patches for fighter+slot names (compiled constants that
    //         are not strings can still reference the old slot; caller warns).
    public static class BinarySlotRemap
    {
        // ---------- Hash40 ----------
        static readonly uint[] CrcTable = BuildCrcTable();
        static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[i] = c;
            }
            return table;
        }

        public static ulong Hash40(string s)
        {
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in Encoding.UTF8.GetBytes(s))
                crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
            crc ^= 0xFFFFFFFFu;
            return ((ulong)(uint)s.Length << 32) | crc;
        }

        // Candidate slot-bearing names for one remap request. {f}=fighter,
        // {slot}=cXX, {num}=XX. Keys and Hash values are matched by Hash40.
        static IEnumerable<string> CandidateNames(string fighter, string slot)
        {
            string num = slot.Substring(1);
            yield return "n" + num + "_index";
            yield return slot + "_index";
            yield return "ui_series_id_" + slot;
            yield return "characall_label_" + slot;
            yield return "characall_label_article_" + slot;
            yield return "nam_stage_name_" + num + "_" + fighter;
            yield return "characall_" + slot;
            yield return fighter + "_" + slot;
            yield return slot + "_" + fighter;
            yield return "ef_" + fighter + "_" + slot;
            yield return "se_" + fighter + "_" + slot;
            yield return "vc_" + fighter + "_" + slot;
            yield return "ui_chara_" + fighter + "_" + num;
            for (int d = 0; d <= 3; d++) yield return "nam_chr" + d + "_" + num + "_" + fighter;
            for (int d = 0; d <= 13; d++) yield return "chara_" + d + "_" + fighter + "_" + num;
        }

        // hash(from-name) -> hash(to-name), applied once per node so swaps are safe.
        static Dictionary<ulong, ulong> BuildHashMap(List<SlotRemapRequest> active)
        {
            var map = new Dictionary<ulong, ulong>();
            foreach (var r in active)
            {
                var fromNames = CandidateNames(r.Fighter, r.FromSlot).ToList();
                var toNames = CandidateNames(r.Fighter, r.ToSlot).ToList();
                for (int i = 0; i < fromNames.Count; i++)
                    map[Hash40(fromNames[i])] = Hash40(toNames[i]);
            }
            return map;
        }

        static HashSet<ulong> MarkerHashes(List<SlotRemapRequest> active)
        {
            var set = new HashSet<ulong>();
            foreach (var r in active)
            {
                set.Add(Hash40("fighter_kind_" + r.Fighter));
                set.Add(Hash40(r.Fighter));
            }
            return set;
        }

        // ---------- PRC ----------
        abstract class PrcNode { }
        sealed class PrcScalar : PrcNode { public byte Type; public byte[] Raw; } // types 1-8, raw payload
        sealed class PrcHash : PrcNode { public ulong Value; }
        sealed class PrcStr : PrcNode { public string Value; }
        sealed class PrcList : PrcNode { public List<PrcNode> Items = new List<PrcNode>(); }
        sealed class PrcStruct : PrcNode { public List<KeyValuePair<ulong, PrcNode>> Entries = new List<KeyValuePair<ulong, PrcNode>>(); }

        sealed class PrcFile
        {
            public List<ulong> HashTable;
            public int RefStart;
            public byte[] Data;
        }

        static ushort ReadU16(byte[] d, int o) { return (ushort)(d[o] | (d[o + 1] << 8)); }
        static uint ReadU32(byte[] d, int o) { return (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24)); }
        static ulong ReadU64(byte[] d, int o) { return ReadU32(d, o) | ((ulong)ReadU32(d, o + 4) << 32); }

        static PrcNode ReadPrcNode(PrcFile f, int pos, int depth)
        {
            if (depth > 64) throw new InvalidDataException("prc nesting too deep");
            if (pos < 0 || pos >= f.Data.Length) throw new InvalidDataException("prc offset out of range");
            byte type = f.Data[pos];
            switch (type)
            {
                case 1: case 2: case 3:
                    return new PrcScalar { Type = type, Raw = Slice(f.Data, pos + 1, 1) };
                case 4: case 5:
                    return new PrcScalar { Type = type, Raw = Slice(f.Data, pos + 1, 2) };
                case 6: case 7: case 8:
                    return new PrcScalar { Type = type, Raw = Slice(f.Data, pos + 1, 4) };
                case 9:
                    {
                        int idx = (int)ReadU32(f.Data, pos + 1);
                        if (idx < 0 || idx >= f.HashTable.Count) throw new InvalidDataException("prc hash index out of range");
                        return new PrcHash { Value = f.HashTable[idx] };
                    }
                case 10:
                    {
                        int strPos = f.RefStart + (int)ReadU32(f.Data, pos + 1);
                        var sb = new StringBuilder();
                        while (strPos < f.Data.Length && f.Data[strPos] != 0) sb.Append((char)f.Data[strPos++]);
                        return new PrcStr { Value = sb.ToString() };
                    }
                case 11:
                    {
                        uint size = ReadU32(f.Data, pos + 1);
                        if (size > 1000000) throw new InvalidDataException("prc list too large");
                        var list = new PrcList();
                        for (int i = 0; i < size; i++)
                        {
                            int off = (int)ReadU32(f.Data, pos + 5 + 4 * i);
                            list.Items.Add(ReadPrcNode(f, pos + off, depth + 1));
                        }
                        return list;
                    }
                case 12:
                    {
                        uint size = ReadU32(f.Data, pos + 1);
                        int refPos = f.RefStart + (int)ReadU32(f.Data, pos + 5);
                        if (size > 1000000) throw new InvalidDataException("prc struct too large");
                        var st = new PrcStruct();
                        for (int i = 0; i < size; i++)
                        {
                            int hashIdx = (int)ReadU32(f.Data, refPos + 8 * i);
                            int off = (int)ReadU32(f.Data, refPos + 8 * i + 4);
                            if (hashIdx < 0 || hashIdx >= f.HashTable.Count) throw new InvalidDataException("prc key hash index out of range");
                            st.Entries.Add(new KeyValuePair<ulong, PrcNode>(f.HashTable[hashIdx], ReadPrcNode(f, pos + off, depth + 1)));
                        }
                        return st;
                    }
                default:
                    throw new InvalidDataException("invalid prc param type " + type);
            }
        }

        static byte[] Slice(byte[] d, int o, int n)
        {
            if (o < 0 || o + n > d.Length) throw new InvalidDataException("prc truncated");
            var r = new byte[n];
            Array.Copy(d, o, r, 0, n);
            return r;
        }

        static PrcStruct ParsePrc(byte[] data)
        {
            if (data.Length < 16 || Encoding.ASCII.GetString(data, 0, 8) != "paracobn")
                throw new InvalidDataException("not a prc file (bad magic)");
            uint hashSize = ReadU32(data, 8);
            uint refSize = ReadU32(data, 12);
            int hashStart = 16;
            int refStart = hashStart + (int)hashSize;
            int paramStart = refStart + (int)refSize;
            if (paramStart >= data.Length) throw new InvalidDataException("prc truncated");
            var f = new PrcFile { Data = data, RefStart = refStart, HashTable = new List<ulong>() };
            for (int i = 0; i < hashSize / 8; i++) f.HashTable.Add(ReadU64(data, hashStart + 8 * i));
            var root = ReadPrcNode(f, paramStart, 0) as PrcStruct;
            if (root == null) throw new InvalidDataException("prc root is not a struct");
            return root;
        }

        sealed class RefWork
        {
            public string Str;                 // non-null for string entries
            public List<KeyValuePair<uint, uint>> Table; // non-null for struct ref tables
            public int ParamOffset;            // offset in param stream to patch
            public int RefOffset;
            public bool Duplicate;
        }

        static byte[] WritePrc(PrcStruct root)
        {
            // Collect hashes in encounter order; table always starts with 0.
            var hashes = new List<ulong> { 0 };
            var hashIndex = new Dictionary<ulong, uint> { { 0, 0 } };
            Action<ulong> addHash = h =>
            {
                if (!hashIndex.ContainsKey(h)) { hashIndex[h] = (uint)hashes.Count; hashes.Add(h); }
            };
            Action<PrcNode> collect = null;
            collect = node =>
            {
                var h = node as PrcHash; if (h != null) addHash(h.Value);
                var l = node as PrcList; if (l != null) foreach (var i in l.Items) collect(i);
                var s = node as PrcStruct;
                if (s != null) foreach (var e in s.Entries) { addHash(e.Key); collect(e.Value); }
            };
            collect(root);

            var paramStream = new MemoryStream();
            var refs = new List<RefWork>();
            Action<PrcNode> writeNode = null;
            Action<PrcStruct> writeStruct = null;
            writeStruct = st =>
            {
                int start = (int)paramStream.Position;
                paramStream.WriteByte(12);
                WriteU32(paramStream, (uint)st.Entries.Count);
                WriteU32(paramStream, 0); // ref offset placeholder
                var sorted = st.Entries.OrderBy(e => e.Key).ToList();
                var work = new RefWork { Table = new List<KeyValuePair<uint, uint>>(), ParamOffset = start + 5 };
                refs.Add(work);
                foreach (var e in sorted)
                {
                    work.Table.Add(new KeyValuePair<uint, uint>(hashIndex[e.Key], (uint)(paramStream.Position - start)));
                    writeNode(e.Value);
                }
            };
            writeNode = node =>
            {
                var sc = node as PrcScalar;
                if (sc != null) { paramStream.WriteByte(sc.Type); paramStream.Write(sc.Raw, 0, sc.Raw.Length); return; }
                var h = node as PrcHash;
                if (h != null) { paramStream.WriteByte(9); WriteU32(paramStream, hashIndex[h.Value]); return; }
                var str = node as PrcStr;
                if (str != null)
                {
                    paramStream.WriteByte(10);
                    refs.Add(new RefWork { Str = str.Value, ParamOffset = (int)paramStream.Position });
                    WriteU32(paramStream, 0);
                    return;
                }
                var list = node as PrcList;
                if (list != null)
                {
                    int start = (int)paramStream.Position;
                    paramStream.WriteByte(11);
                    WriteU32(paramStream, (uint)list.Items.Count);
                    int tablePos = start + 5;
                    for (int i = 0; i < list.Items.Count; i++) WriteU32(paramStream, 0);
                    for (int i = 0; i < list.Items.Count; i++)
                    {
                        int itemPos = (int)paramStream.Position;
                        paramStream.Position = tablePos + 4 * i;
                        WriteU32(paramStream, (uint)(itemPos - start));
                        paramStream.Position = itemPos;
                        writeNode(list.Items[i]);
                    }
                    return;
                }
                var st = node as PrcStruct;
                if (st != null) { writeStruct(st); return; }
                throw new InvalidDataException("unknown prc node");
            };
            writeStruct(root);

            // Assign ref offsets, deduplicating identical strings/tables.
            int refOffset = 0;
            var seenRefs = new Dictionary<string, int>();
            foreach (var r in refs)
            {
                string key = r.Str != null ? "s:" + r.Str
                    : "t:" + string.Join(",", r.Table.Select(e => e.Key + ":" + e.Value).ToArray());
                int existing;
                if (seenRefs.TryGetValue(key, out existing))
                {
                    r.Duplicate = true;
                    r.RefOffset = existing;
                }
                else
                {
                    r.RefOffset = refOffset;
                    seenRefs[key] = refOffset;
                    refOffset += r.Str != null ? r.Str.Length + 1 : 8 * r.Table.Count;
                }
            }

            byte[] paramBytes = paramStream.ToArray();
            foreach (var r in refs)
            {
                paramBytes[r.ParamOffset] = (byte)r.RefOffset;
                paramBytes[r.ParamOffset + 1] = (byte)(r.RefOffset >> 8);
                paramBytes[r.ParamOffset + 2] = (byte)(r.RefOffset >> 16);
                paramBytes[r.ParamOffset + 3] = (byte)(r.RefOffset >> 24);
            }

            var outStream = new MemoryStream();
            outStream.Write(Encoding.ASCII.GetBytes("paracobn"), 0, 8);
            WriteU32(outStream, (uint)(8 * hashes.Count));
            WriteU32(outStream, (uint)refOffset);
            foreach (ulong h in hashes) { WriteU32(outStream, (uint)h); WriteU32(outStream, (uint)(h >> 32)); }
            foreach (var r in refs)
            {
                if (r.Duplicate) continue;
                if (r.Str != null)
                {
                    var b = Encoding.ASCII.GetBytes(r.Str);
                    outStream.Write(b, 0, b.Length);
                    outStream.WriteByte(0);
                }
                else
                {
                    foreach (var e in r.Table) { WriteU32(outStream, e.Key); WriteU32(outStream, e.Value); }
                }
            }
            outStream.Write(paramBytes, 0, paramBytes.Length);
            return outStream.ToArray();
        }

        static void WriteU32(Stream s, uint v)
        {
            s.WriteByte((byte)v); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 24));
        }

        static bool ContainsMarker(PrcNode node, HashSet<ulong> markers, HashSet<string> markerNames)
        {
            var h = node as PrcHash; if (h != null) return markers.Contains(h.Value);
            var str = node as PrcStr; if (str != null) return markerNames.Contains(str.Value.ToLowerInvariant());
            var l = node as PrcList; if (l != null) return l.Items.Any(i => ContainsMarker(i, markers, markerNames));
            var s = node as PrcStruct;
            if (s != null) return s.Entries.Any(e => ContainsMarker(e.Value, markers, markerNames));
            return false;
        }

        static bool StructHasDirectMarker(PrcStruct st, HashSet<ulong> markers, HashSet<string> markerNames)
        {
            return st.Entries.Any(e =>
            {
                var h = e.Value as PrcHash; if (h != null) return markers.Contains(h.Value);
                var str = e.Value as PrcStr; if (str != null) return markerNames.Contains(str.Value.ToLowerInvariant());
                return false;
            });
        }

        static int TransformPrc(PrcNode node, Dictionary<ulong, ulong> map, List<SlotRemapRequest> active,
            HashSet<ulong> markers, HashSet<string> markerNames, bool scoped, bool inScope)
        {
            int changed = 0;
            var h = node as PrcHash;
            if (h != null && inScope)
            {
                ulong to;
                if (map.TryGetValue(h.Value, out to) && to != h.Value) { h.Value = to; changed++; }
                return changed;
            }
            var str = node as PrcStr;
            if (str != null && inScope)
            {
                string updated = ModLinkEngine.RewriteSlotText(str.Value, active);
                if (updated != str.Value) { str.Value = updated; changed++; }
                return changed;
            }
            var list = node as PrcList;
            if (list != null)
            {
                foreach (var item in list.Items)
                    changed += TransformPrc(item, map, active, markers, markerNames, scoped, inScope);
                return changed;
            }
            var st = node as PrcStruct;
            if (st != null)
            {
                bool childScope = inScope || !scoped || StructHasDirectMarker(st, markers, markerNames);
                for (int i = 0; i < st.Entries.Count; i++)
                {
                    var e = st.Entries[i];
                    ulong key = e.Key;
                    if (childScope)
                    {
                        ulong to;
                        if (map.TryGetValue(key, out to) && to != key) { key = to; changed++; }
                    }
                    // v1.7.8: vc_narration_characall_<fighter>_cXX value only under
                    // its own characall_label_cXX key (group labels stay put).
                    bool characallHandled = false;
                    if (childScope)
                    {
                        var vh = e.Value as PrcHash;
                        if (vh != null)
                        {
                            foreach (var r in active)
                            {
                                if (e.Key != Hash40("characall_label_" + r.FromSlot)
                                    && e.Key != Hash40("characall_label_article_" + r.FromSlot)) continue;
                                foreach (var suffix in new[] { "", "_article" })
                                {
                                    if (vh.Value == Hash40("vc_narration_characall_" + r.Fighter + "_" + r.FromSlot + suffix))
                                    {
                                        vh.Value = Hash40("vc_narration_characall_" + r.Fighter + "_" + r.ToSlot + suffix);
                                        changed++; characallHandled = true;
                                    }
                                }
                            }
                        }
                    }
                    if (!characallHandled)
                        changed += TransformPrc(e.Value, map, active, markers, markerNames, scoped, childScope);
                    st.Entries[i] = new KeyValuePair<ulong, PrcNode>(key, e.Value);
                }
            }
            return changed;
        }

        // Returns remapped bytes, or null when nothing changed. Throws on parse failure.
        public static byte[] RemapPrc(byte[] data, List<SlotRemapRequest> active, out int changes)
        {
            var root = ParsePrc(data);
            var markers = MarkerHashes(active);
            var markerNames = new HashSet<string>();
            foreach (var r in active) { markerNames.Add("fighter_kind_" + r.Fighter); markerNames.Add(r.Fighter); }
            bool scoped = ContainsMarker(root, markers, markerNames);
            changes = TransformPrc(root, BuildHashMap(active), active, markers, markerNames, scoped, !scoped);
            if (changes == 0) return null;
            return WritePrc(root);
        }

        // Test hooks: build a prc from a root struct description is overkill;
        // expose round-trip helpers for SelfTestV173.
        public static byte[] BuildTestPrc()
        {
            var entry = new PrcStruct();
            entry.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("name_id"), new PrcHash { Value = Hash40("fighter_kind_mario") }));
            entry.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("n02_index"), new PrcScalar { Type = 3, Raw = new byte[] { 2 } }));
            entry.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("n03_index"), new PrcScalar { Type = 3, Raw = new byte[] { 3 } }));
            entry.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("ui_series_id_c03"), new PrcHash { Value = Hash40("ui_series_mario") }));
            entry.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("characall_label_c03"), new PrcHash { Value = Hash40("vc_narration_characall_mario") }));
            entry.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("color_num"), new PrcScalar { Type = 3, Raw = new byte[] { 8 } }));
            var other = new PrcStruct();
            other.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("name_id"), new PrcHash { Value = Hash40("fighter_kind_link") }));
            other.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("n03_index"), new PrcScalar { Type = 3, Raw = new byte[] { 3 } }));
            var root = new PrcStruct();
            var list = new PrcList();
            list.Items.Add(entry);
            list.Items.Add(other);
            root.Entries.Add(new KeyValuePair<ulong, PrcNode>(Hash40("db_root"), list));
            return WritePrc(root);
        }

        public static bool TestPrcHasKey(byte[] data, string key, int entryIndex)
        {
            var root = ParsePrc(data);
            var list = (PrcList)root.Entries[0].Value;
            var entry = (PrcStruct)list.Items[entryIndex];
            // Keys must stay sorted for binary-search lookups.
            for (int i = 1; i < entry.Entries.Count; i++)
                if (entry.Entries[i].Key < entry.Entries[i - 1].Key) return false;
            return entry.Entries.Any(e => e.Key == Hash40(key));
        }

        // ---------- MSBT ----------
        static uint MsbtLabelBucket(string label, uint bucketCount)
        {
            uint hash = 0;
            foreach (char c in label) hash = hash * 0x492u + c;
            return bucketCount == 0 ? 0 : hash % bucketCount;
        }

        // Returns remapped bytes, or null when nothing changed. Throws on parse failure.
        public static byte[] RemapMsbt(byte[] data, List<SlotRemapRequest> active, out int changes)
        {
            changes = 0;
            if (data.Length < 0x20 || Encoding.ASCII.GetString(data, 0, 8) != "MsgStdBn")
                throw new InvalidDataException("not an msbt file (bad magic)");
            bool littleEndian = ReadU16(data, 8) == 0xFEFF;
            if (!littleEndian) throw new InvalidDataException("big-endian msbt not supported");
            int sectionCount = ReadU16(data, 0x0E);

            // Walk sections, remembering spans so untouched sections copy verbatim.
            var sections = new List<KeyValuePair<string, byte[]>>(); // tag -> body
            int pos = 0x20;
            for (int i = 0; i < sectionCount && pos + 16 <= data.Length; i++)
            {
                string tag = Encoding.ASCII.GetString(data, pos, 4);
                uint size = ReadU32(data, pos + 4);
                if (pos + 16 + size > data.Length) throw new InvalidDataException("msbt section truncated");
                sections.Add(new KeyValuePair<string, byte[]>(tag, Slice(data, pos + 16, (int)size)));
                pos += 16 + (int)((size + 15) & ~15u);
            }

            for (int s = 0; s < sections.Count; s++)
            {
                if (sections[s].Key == "LBL1")
                {
                    byte[] body = sections[s].Value;
                    uint bucketCount = ReadU32(body, 0);
                    var labels = new List<KeyValuePair<string, uint>>();
                    for (int b = 0; b < bucketCount; b++)
                    {
                        uint count = ReadU32(body, 4 + 8 * b);
                        int off = (int)ReadU32(body, 8 + 8 * b);
                        for (int i = 0; i < count; i++)
                        {
                            int len = body[off];
                            string label = Encoding.ASCII.GetString(body, off + 1, len);
                            uint index = ReadU32(body, off + 1 + len);
                            labels.Add(new KeyValuePair<string, uint>(label, index));
                            off += 1 + len + 4;
                        }
                    }
                    int labelChanges = 0;
                    var renamed = labels.Select(l =>
                    {
                        string updated = ModLinkEngine.RewriteSlotText(l.Key, active);
                        if (updated != l.Key) labelChanges++;
                        return new KeyValuePair<string, uint>(updated, l.Value);
                    }).ToList();
                    changes += labelChanges;
                    if (labelChanges > 0)
                    {
                        var buckets = new List<KeyValuePair<string, uint>>[bucketCount];
                        for (int b = 0; b < bucketCount; b++) buckets[b] = new List<KeyValuePair<string, uint>>();
                        foreach (var l in renamed) buckets[MsbtLabelBucket(l.Key, bucketCount)].Add(l);
                        var ms = new MemoryStream();
                        WriteU32(ms, bucketCount);
                        int offset = 4 + 8 * (int)bucketCount;
                        foreach (var bucket in buckets)
                        {
                            WriteU32(ms, (uint)bucket.Count);
                            WriteU32(ms, (uint)offset);
                            foreach (var l in bucket) offset += 1 + l.Key.Length + 4;
                        }
                        foreach (var bucket in buckets)
                            foreach (var l in bucket)
                            {
                                ms.WriteByte((byte)l.Key.Length);
                                var lb = Encoding.ASCII.GetBytes(l.Key);
                                ms.Write(lb, 0, lb.Length);
                                WriteU32(ms, l.Value);
                            }
                        sections[s] = new KeyValuePair<string, byte[]>("LBL1", ms.ToArray());
                    }
                }
                else if (sections[s].Key == "TXT2")
                {
                    byte[] body = (byte[])sections[s].Value.Clone();
                    int patched = PatchSlotStringsInPlace(body, active);
                    if (patched > 0) { changes += patched; sections[s] = new KeyValuePair<string, byte[]>("TXT2", body); }
                }
            }

            if (changes == 0) return null;
            var outStream = new MemoryStream();
            outStream.Write(Slice(data, 0, 0x20), 0, 0x20);
            foreach (var section in sections)
            {
                var tagBytes = Encoding.ASCII.GetBytes(section.Key);
                outStream.Write(tagBytes, 0, 4);
                WriteU32(outStream, (uint)section.Value.Length);
                for (int i = 0; i < 8; i++) outStream.WriteByte(0);
                outStream.Write(section.Value, 0, section.Value.Length);
                int pad = (16 - (section.Value.Length % 16)) % 16;
                for (int i = 0; i < pad; i++) outStream.WriteByte(0xAB);
            }
            byte[] result = outStream.ToArray();
            // Patch total file size at 0x12.
            result[0x12] = (byte)result.Length;
            result[0x13] = (byte)(result.Length >> 8);
            result[0x14] = (byte)(result.Length >> 16);
            result[0x15] = (byte)(result.Length >> 24);
            return result;
        }

        public static byte[] BuildTestMsbt()
        {
            var labels = new List<KeyValuePair<string, uint>>
            {
                new KeyValuePair<string, uint>("nam_chr1_02_mario", 0),
                new KeyValuePair<string, uint>("nam_chr1_03_mario", 1),
                new KeyValuePair<string, uint>("nam_chr1_03_link", 2),
            };
            uint bucketCount = 101;
            var buckets = new List<KeyValuePair<string, uint>>[bucketCount];
            for (int b = 0; b < bucketCount; b++) buckets[b] = new List<KeyValuePair<string, uint>>();
            foreach (var l in labels) buckets[MsbtLabelBucket(l.Key, bucketCount)].Add(l);
            var lbl = new MemoryStream();
            WriteU32(lbl, bucketCount);
            int offset = 4 + 8 * (int)bucketCount;
            foreach (var bucket in buckets)
            {
                WriteU32(lbl, (uint)bucket.Count);
                WriteU32(lbl, (uint)offset);
                foreach (var l in bucket) offset += 1 + l.Key.Length + 4;
            }
            foreach (var bucket in buckets)
                foreach (var l in bucket)
                {
                    lbl.WriteByte((byte)l.Key.Length);
                    var lb = Encoding.ASCII.GetBytes(l.Key);
                    lbl.Write(lb, 0, lb.Length);
                    WriteU32(lbl, l.Value);
                }
            var txt = new MemoryStream();
            WriteU32(txt, 3);
            string[] texts = { "Mario", "Mario", "Link" };
            int txtOffset = 4 + 4 * texts.Length;
            foreach (var t in texts) { WriteU32(txt, (uint)txtOffset); txtOffset += 2 * (t.Length + 1); }
            foreach (var t in texts)
            {
                var tb = Encoding.Unicode.GetBytes(t + "\0");
                txt.Write(tb, 0, tb.Length);
            }
            var outStream = new MemoryStream();
            var header = new byte[0x20];
            Array.Copy(Encoding.ASCII.GetBytes("MsgStdBn"), header, 8);
            header[8] = 0xFF; header[9] = 0xFE; // little-endian BOM as stored
            header[0x0C] = 1; // UTF-16
            header[0x0D] = 3; // version
            header[0x0E] = 2; // section count
            outStream.Write(header, 0, header.Length);
            foreach (var section in new[]
            {
                new KeyValuePair<string, byte[]>("LBL1", lbl.ToArray()),
                new KeyValuePair<string, byte[]>("TXT2", txt.ToArray())
            })
            {
                outStream.Write(Encoding.ASCII.GetBytes(section.Key), 0, 4);
                WriteU32(outStream, (uint)section.Value.Length);
                for (int i = 0; i < 8; i++) outStream.WriteByte(0);
                outStream.Write(section.Value, 0, section.Value.Length);
                int pad = (16 - (section.Value.Length % 16)) % 16;
                for (int i = 0; i < pad; i++) outStream.WriteByte(0xAB);
            }
            byte[] result = outStream.ToArray();
            result[0x12] = (byte)result.Length;
            result[0x13] = (byte)(result.Length >> 8);
            result[0x14] = (byte)(result.Length >> 16);
            result[0x15] = (byte)(result.Length >> 24);
            return result;
        }

        // Verifies a label exists AND sits in the bucket its hash dictates.
        public static bool TestMsbtLabelLookup(byte[] data, string label)
        {
            int sectionCount = ReadU16(data, 0x0E);
            int pos = 0x20;
            for (int i = 0; i < sectionCount && pos + 16 <= data.Length; i++)
            {
                string tag = Encoding.ASCII.GetString(data, pos, 4);
                uint size = ReadU32(data, pos + 4);
                if (tag == "LBL1")
                {
                    int body = pos + 16;
                    uint bucketCount = ReadU32(data, body);
                    uint bucket = MsbtLabelBucket(label, bucketCount);
                    uint count = ReadU32(data, body + 4 + 8 * (int)bucket);
                    int off = body + (int)ReadU32(data, body + 8 + 8 * (int)bucket);
                    for (int j = 0; j < count; j++)
                    {
                        int len = data[off];
                        string found = Encoding.ASCII.GetString(data, off + 1, len);
                        if (found == label) return true;
                        off += 1 + len + 4;
                    }
                    return false;
                }
                pos += 16 + (int)((size + 15) & ~15u);
            }
            return false;
        }

        // ---------- Same-length string patching (.nro, sound banks, TXT2) ----------
        // Finds printable ASCII runs (and UTF-16LE ASCII runs), applies the
        // fighter-scoped text rewriter, and writes back only same-length results.
        public static int PatchSlotStringsInPlace(byte[] data, List<SlotRemapRequest> active)
        {
            int patched = 0;
            // ASCII runs
            int i = 0;
            while (i < data.Length)
            {
                if (data[i] >= 0x20 && data[i] < 0x7F)
                {
                    int start = i;
                    while (i < data.Length && data[i] >= 0x20 && data[i] < 0x7F) i++;
                    if (i - start >= 4)
                    {
                        string run = Encoding.ASCII.GetString(data, start, i - start);
                        string updated = ModLinkEngine.RewriteSlotText(run, active);
                        if (updated != run && updated.Length == run.Length)
                        {
                            var b = Encoding.ASCII.GetBytes(updated);
                            Array.Copy(b, 0, data, start, b.Length);
                            patched++;
                        }
                    }
                }
                else i++;
            }
            // UTF-16LE ASCII runs
            i = 0;
            while (i + 1 < data.Length)
            {
                if (data[i] >= 0x20 && data[i] < 0x7F && data[i + 1] == 0)
                {
                    int start = i;
                    var sb = new StringBuilder();
                    while (i + 1 < data.Length && data[i] >= 0x20 && data[i] < 0x7F && data[i + 1] == 0)
                    {
                        sb.Append((char)data[i]);
                        i += 2;
                    }
                    if (sb.Length >= 4)
                    {
                        string run = sb.ToString();
                        string updated = ModLinkEngine.RewriteSlotText(run, active);
                        if (updated != run && updated.Length == run.Length)
                        {
                            for (int k = 0; k < updated.Length; k++) data[start + 2 * k] = (byte)updated[k];
                            patched++;
                        }
                    }
                }
                else i++;
            }
            return patched;
        }
    }
}
