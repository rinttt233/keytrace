using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Keytrace
{
    public class MappingSet
    {
        public int Id;
        public string Name;
        public long Created;
        public Dictionary<int, int> Rules = new Dictionary<int, int>();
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
                            int setId, src, dst;
                            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out setId)) continue;
                            if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out src)) continue;
                            if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out dst)) continue;
                            if (!Ui.IsKnownKey(src) || !Ui.IsKnownKey(dst) || src == dst) continue;
                            MappingSet s = Find(setId);
                            if (s == null) continue;
                            s.Rules[src] = dst;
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

        private void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Keytrace mappings v1");
            for (int i = 0; i < sets.Count; i++)
            {
                MappingSet s = sets[i];
                sb.Append("set\t").Append(s.Id.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(s.Name.Replace('\t', ' ')).Append('\t')
                  .Append(s.Created.ToString(CultureInfo.InvariantCulture)).Append('\n');
                foreach (KeyValuePair<int, int> kv in s.Rules)
                    sb.Append("rule\t").Append(s.Id.ToString(CultureInfo.InvariantCulture)).Append('\t')
                      .Append(kv.Key.ToString(CultureInfo.InvariantCulture)).Append('\t')
                      .Append(kv.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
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

        public void AddOrUpdateRule(int setId, int src, int dst)
        {
            if (!Ui.IsKnownKey(src) || !Ui.IsKnownKey(dst)) throw new ArgumentException("只能选择键盘上存在的按键。");
            if (src == dst) throw new ArgumentException("映射键和被映射键不能相同。");
            MappingSet s = Find(setId);
            if (s == null) throw new ArgumentException("映射不存在。");
            s.Rules[src] = dst;
            Save();
        }

        public void RemoveRule(int setId, int src)
        {
            MappingSet s = Find(setId);
            if (s == null) return;
            if (s.Rules.Remove(src)) Save();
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

        public Dictionary<int, int> RulesForGroup(int groupId)
        {
            int id = ActiveSetId(groupId);
            MappingSet s = id > 0 ? Find(id) : null;
            if (s == null) return new Dictionary<int, int>();
            return new Dictionary<int, int>(s.Rules);
        }
    }
}
