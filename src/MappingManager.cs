using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Keytrace
{
    public class KeyCombo
    {
        public List<int> Keys = new List<int>();

        public KeyCombo() { }

        public KeyCombo(IEnumerable<int> keys)
        {
            if (keys != null) Keys.AddRange(keys);
            Normalize();
        }

        public KeyCombo Clone()
        {
            KeyCombo c = new KeyCombo();
            c.Keys.AddRange(Keys);
            return c;
        }

        public static bool IsModifier(int vk)
        {
            int r = ModifierRank(vk);
            return r >= 0;
        }

        public static int ModifierRank(int vk)
        {
            if (vk == 0x11 || vk == 0xA2 || vk == 0xA3) return 0; // Ctrl
            if (vk == 0x10 || vk == 0xA0 || vk == 0xA1) return 1; // Shift
            if (vk == 0x12 || vk == 0xA4 || vk == 0xA5) return 2; // Alt
            if (vk == 0x5B || vk == 0x5C) return 3;              // Win
            return -1;
        }

        public static int CanonicalModifier(int vk)
        {
            int r = ModifierRank(vk);
            if (r == 0) return 0xA2;
            if (r == 1) return 0xA0;
            if (r == 2) return 0xA4;
            if (r == 3) return 0x5B;
            return vk;
        }

        public void Normalize()
        {
            List<int> mods = new List<int>();
            List<int> rest = new List<int>();
            for (int i = 0; i < Keys.Count; i++)
            {
                int vk = Keys[i];
                if (vk <= 0) continue;
                if (IsModifier(vk))
                {
                    int c = CanonicalModifier(vk);
                    if (!mods.Contains(c)) mods.Add(c);
                }
                else if (!rest.Contains(vk)) rest.Add(vk);
            }
            mods.Sort(delegate (int a, int b) { return ModifierRank(a).CompareTo(ModifierRank(b)); });
            Keys.Clear();
            Keys.AddRange(mods);
            Keys.AddRange(rest);
        }

        public string Signature
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < Keys.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(Keys[i].ToString(CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }

        public string Text
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < Keys.Count; i++)
                {
                    if (i > 0) sb.Append('+');
                    int vk = Keys[i];
                    int r = ModifierRank(vk);
                    if (r == 0) sb.Append("Ctrl");
                    else if (r == 1) sb.Append("Shift");
                    else if (r == 2) sb.Append("Alt");
                    else if (r == 3) sb.Append("Win");
                    else sb.Append(Ui.KeyName(vk));
                }
                return sb.Length == 0 ? "—" : sb.ToString();
            }
        }

        public int ModifierMask
        {
            get
            {
                int mask = 0;
                for (int i = 0; i < Keys.Count; i++)
                {
                    int r = ModifierRank(Keys[i]);
                    if (r >= 0) mask |= (1 << r);
                }
                return mask;
            }
        }

        public int MainKey
        {
            get
            {
                for (int i = Keys.Count - 1; i >= 0; i--)
                    if (!IsModifier(Keys[i])) return Keys[i];
                return 0;
            }
        }

        public bool HasModifierOnly
        {
            get { return MainKey == 0 && Keys.Count > 0; }
        }

        /// <summary>小键盘按键在不同 NumLock/Shift 状态下会给出不同 VK；按扫描码统一成 NumLock 开启时的导航键。</summary>
        public static int NormalizeNumpadEvent(int vk, int scan, bool extended)
        {
            if (extended) return vk;
            switch (scan)
            {
                case 0x47: return 0x24; // Numpad7 / Home
                case 0x48: return 0x26; // Numpad8 / Up
                case 0x49: return 0x21; // Numpad9 / PageUp
                case 0x4B: return 0x25; // Numpad4 / Left
                case 0x4C: return 0x0C; // Numpad5 / Clear
                case 0x4D: return 0x27; // Numpad6 / Right
                case 0x4F: return 0x23; // Numpad1 / End
                case 0x50: return 0x28; // Numpad2 / Down
                case 0x51: return 0x22; // Numpad3 / PageDown
                case 0x52: return 0x2D; // Numpad0 / Insert
                case 0x53: return 0x2E; // NumpadDecimal / Delete
            }
            return vk;
        }

        /// <summary>规则源键若是手动选的小键盘数字，也统一成导航键（目标键不做此转换）。</summary>
        public static int NormalizeSourceKey(int vk)
        {
            switch (vk)
            {
                case 0x60: return 0x2D; // Numpad0 / Insert
                case 0x61: return 0x23; // Numpad1 / End
                case 0x62: return 0x28; // Numpad2 / Down
                case 0x63: return 0x22; // Numpad3 / PageDown
                case 0x64: return 0x25; // Numpad4 / Left
                case 0x65: return 0x0C; // Numpad5 / Clear
                case 0x66: return 0x27; // Numpad6 / Right
                case 0x67: return 0x24; // Numpad7 / Home
                case 0x68: return 0x26; // Numpad8 / Up
                case 0x69: return 0x21; // Numpad9 / PageUp
                case 0x6E: return 0x2E; // NumpadDecimal / Delete
            }
            return vk;
        }

        public void NormalizeSource()
        {
            for (int i = 0; i < Keys.Count; i++) Keys[i] = NormalizeSourceKey(Keys[i]);
            Normalize();
        }

        public static KeyCombo Parse(string s)
        {
            KeyCombo c = new KeyCombo();
            if (string.IsNullOrEmpty(s)) return c;
            string[] parts = s.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                int vk;
                if (int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out vk))
                    c.Keys.Add(vk);
            }
            c.Normalize();
            return c;
        }

        public bool IsValid()
        {
            if (Keys.Count == 0 || Keys.Count > 5) return false;
            for (int i = 0; i < Keys.Count; i++)
                if (!Ui.IsKnownKey(Keys[i])) return false;
            return true;
        }
    }

    public class MappingRule
    {
        public KeyCombo Source = new KeyCombo();
        public KeyCombo Target = new KeyCombo();

        public MappingRule Clone()
        {
            MappingRule r = new MappingRule();
            r.Source = Source.Clone();
            r.Target = Target.Clone();
            return r;
        }
    }

    public class MappingSet
    {
        public int Id;
        public string Name;
        public long Created;
        public List<MappingRule> Rules = new List<MappingRule>();
        public bool NumpadArrows = true;
    }

    /// <summary>映射配置所有分组共用；每个分组只单独保存“启用哪一套”。</summary>
    public class MappingManager
    {
        private const string DefaultName = "默认映射";
        private readonly string root;
        private readonly string file;
        private readonly List<MappingSet> sets = new List<MappingSet>();

        public MappingManager(string dataRoot)
        {
            root = dataRoot;
            Directory.CreateDirectory(root);
            file = Path.Combine(root, "mappings.txt");
            Load();
        }

        public IList<MappingSet> All { get { return sets; } }
        public int Count { get { return sets.Count; } }

        public MappingSet Find(int id)
        {
            for (int i = 0; i < sets.Count; i++)
                if (sets[i].Id == id) return sets[i];
            return null;
        }

        public MappingSet ByName(string name)
        {
            for (int i = 0; i < sets.Count; i++)
                if (string.Equals(sets[i].Name, name, StringComparison.CurrentCultureIgnoreCase))
                    return sets[i];
            return null;
        }

        private void Load()
        {
            if (File.Exists(file))
            {
                try
                {
                    string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line[0] == '#') continue;
                        string[] p = line.Split('\t');
                        if (p[0] == "set" && p.Length >= 3)
                        {
                            int id;
                            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) continue;
                            if (id <= 0 || Find(id) != null) continue;
                            MappingSet s = new MappingSet();
                            s.Id = id;
                            s.Name = GroupManager.SanitizeName(p[2]);
                            if (s.Name.Length == 0) s.Name = "映射 " + id;
                            if (p.Length > 3)
                                long.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Created);
                            sets.Add(s);
                        }
                        else if (p[0] == "rule" && p.Length >= 4)
                        {
                            // 旧格式：单个键；读到后转换成组合
                            int setId, src, dst;
                            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out setId)) continue;
                            if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out src)) continue;
                            if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out dst)) continue;
                            KeyCombo cs = new KeyCombo(new int[] { src });
                            KeyCombo ct = new KeyCombo(new int[] { dst });
                            AddLoadedRule(setId, cs, ct);
                        }
                        else if (p[0] == "rule2" && p.Length >= 4)
                        {
                            int setId;
                            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out setId)) continue;
                            AddLoadedRule(setId, KeyCombo.Parse(p[2]), KeyCombo.Parse(p[3]));
                        }
                        else if (p[0] == "option" && p.Length >= 4)
                        {
                            int setId;
                            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out setId)) continue;
                            MappingSet s = Find(setId);
                            if (s != null && p[2] == "numpadArrows") s.NumpadArrows = p[3] != "0";
                        }
                    }
                }
                catch { }
            }
            if (sets.Count == 0)
            {
                MappingSet s = new MappingSet();
                s.Id = 1;
                s.Name = DefaultName;
                s.Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                sets.Add(s);
                Save();
            }
            sets.Sort(delegate (MappingSet a, MappingSet b) { return a.Id.CompareTo(b.Id); });
        }

        private void AddLoadedRule(int setId, KeyCombo src, KeyCombo dst)
        {
            MappingSet s = Find(setId);
            if (s == null) return;
            src.NormalizeSource();
            dst.Normalize();
            if (!src.IsValid() || !dst.IsValid()) return;
            if (src.Signature == dst.Signature) return;
            for (int i = 0; i < s.Rules.Count; i++)
                if (s.Rules[i].Source.Signature == src.Signature) return;
            MappingRule r = new MappingRule();
            r.Source = src;
            r.Target = dst;
            s.Rules.Add(r);
        }

        private void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Keytrace mappings v2");
            for (int i = 0; i < sets.Count; i++)
            {
                MappingSet s = sets[i];
                sb.Append("set\t").Append(s.Id.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(s.Name.Replace('\t', ' ')).Append('\t')
                  .Append(s.Created.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("option\t").Append(s.Id.ToString(CultureInfo.InvariantCulture))
                  .Append("\tnumpadArrows\t").Append(s.NumpadArrows ? "1" : "0").Append('\n');
                for (int j = 0; j < s.Rules.Count; j++)
                {
                    MappingRule r = s.Rules[j];
                    sb.Append("rule2\t").Append(s.Id.ToString(CultureInfo.InvariantCulture)).Append('\t')
                      .Append(r.Source.Signature).Append('\t').Append(r.Target.Signature).Append('\n');
                }
            }
            string tmp = file + ".tmp";
            try
            {
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(file)) File.Replace(tmp, file, null);
                else File.Move(tmp, file);
            }
            catch
            {
                try { File.Copy(tmp, file, true); File.Delete(tmp); } catch { }
            }
        }

        public MappingSet Create(string name)
        {
            name = GroupManager.SanitizeName(name);
            if (name.Length == 0) throw new ArgumentException("映射名称不能为空。");
            if (ByName(name) != null) throw new ArgumentException("已存在同名映射。");
            int id = 1;
            for (int i = 0; i < sets.Count; i++)
                if (sets[i].Id >= id) id = sets[i].Id + 1;
            MappingSet s = new MappingSet();
            s.Id = id;
            s.Name = name;
            s.Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            sets.Add(s);
            sets.Sort(delegate (MappingSet a, MappingSet b) { return a.Id.CompareTo(b.Id); });
            Save();
            return s;
        }

        public void Rename(int id, string name)
        {
            MappingSet s = Find(id);
            if (s == null) return;
            name = GroupManager.SanitizeName(name);
            if (name.Length == 0) throw new ArgumentException("映射名称不能为空。");
            MappingSet same = ByName(name);
            if (same != null && same.Id != id) throw new ArgumentException("已存在同名映射。");
            s.Name = name;
            Save();
        }

        public bool Delete(int id, out string error)
        {
            error = null;
            MappingSet s = Find(id);
            if (s == null) { error = "映射不存在。"; return false; }
            if (sets.Count <= 1) { error = "至少需要保留一套映射。"; return false; }
            sets.Remove(s);
            Save();
            return true;
        }

        public void SetNumpadArrows(int id, bool enabled)
        {
            MappingSet s = Find(id);
            if (s == null) return;
            s.NumpadArrows = enabled;
            Save();
        }

        public void AddOrUpdateRule(int setId, KeyCombo src, KeyCombo dst)
        {
            src = src == null ? new KeyCombo() : src.Clone();
            dst = dst == null ? new KeyCombo() : dst.Clone();
            src.NormalizeSource();
            dst.Normalize();
            if (!src.IsValid() || !dst.IsValid()) throw new ArgumentException("只能选择键盘上存在的按键。");
            if (src.Signature == dst.Signature) throw new ArgumentException("映射键和被映射键不能相同。");
            MappingSet s = Find(setId);
            if (s == null) throw new ArgumentException("映射不存在。");
            for (int i = 0; i < s.Rules.Count; i++)
            {
                if (s.Rules[i].Source.Signature == src.Signature)
                {
                    s.Rules[i].Target = dst;
                    Save();
                    return;
                }
            }
            MappingRule r = new MappingRule();
            r.Source = src;
            r.Target = dst;
            s.Rules.Add(r);
            Save();
        }

        public void RemoveRule(int setId, string sourceSignature)
        {
            MappingSet s = Find(setId);
            if (s == null) return;
            for (int i = 0; i < s.Rules.Count; i++)
            {
                if (s.Rules[i].Source.Signature == sourceSignature)
                {
                    s.Rules.RemoveAt(i);
                    Save();
                    return;
                }
            }
        }

        // ---------------------------------------------------------- 每个分组独立选择

        private string SelectionFile(int groupId)
        {
            return Path.Combine(root, "mapping_g" + groupId.ToString(CultureInfo.InvariantCulture) + ".txt");
        }

        public int ActiveSetId(int groupId)
        {
            try
            {
                string f = SelectionFile(groupId);
                if (!File.Exists(f)) return 0;
                int id;
                if (!int.TryParse(File.ReadAllText(f, Encoding.UTF8).Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return 0;
                return Find(id) == null ? 0 : id;
            }
            catch { return 0; }
        }

        public void SetActiveSetId(int groupId, int setId)
        {
            if (setId != 0 && Find(setId) == null) setId = 0;
            try
            {
                File.WriteAllText(SelectionFile(groupId),
                    setId.ToString(CultureInfo.InvariantCulture), new UTF8Encoding(false));
            }
            catch { }
        }

        public List<MappingRule> RulesForGroup(int groupId)
        {
            int id = ActiveSetId(groupId);
            MappingSet s = id > 0 ? Find(id) : null;
            List<MappingRule> list = new List<MappingRule>();
            if (s == null) return list;
            for (int i = 0; i < s.Rules.Count; i++) list.Add(s.Rules[i].Clone());
            return list;
        }
    }
}
