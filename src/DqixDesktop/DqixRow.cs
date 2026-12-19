using System;
using System.Collections;
using System.Collections.Generic;
using System.Dynamic;
using System.Globalization;
using System.Reflection;

namespace Dqix.Data
{
    /// <summary>
    /// One catalog row, as a named value bag. This replaces System.Management.Automation.PSObject:
    /// the decoders never see a PowerShell object, and the same member names are used.
    /// Insertion order is kept, because the catalog writes a row in header order.
    /// </summary>
    public sealed partial class DqixRow : DynamicObject, IEnumerable<KeyValuePair<string, object>>
    {
        readonly List<string> order = new List<string>();
        readonly Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);

        public DqixRow() { }

        public DqixRow(IDictionary<string, object> source)
        {
            if (source == null) return;
            foreach (KeyValuePair<string, object> pair in source) Add(pair.Key, pair.Value);
        }

        public int Count { get { return values.Count; } }

        // The PowerShell host used PSObject rows before the port. Dynamic member access keeps the
        // same `$row.Name` reads and writes in scripts while the compiled app keeps the value bag.
        public override bool TryGetMember(GetMemberBinder binder, out object result)
        {
            result = Value(binder.Name);
            return true;
        }

        public override bool TrySetMember(SetMemberBinder binder, object value)
        {
            Add(binder.Name, value);
            return true;
        }

        public string[] Names
        {
            get
            {
                string[] names = new string[order.Count];
                order.CopyTo(names);
                return names;
            }
        }

        public object this[string name]
        {
            get { return Value(name); }
            set { Add(name, value); }
        }

        public void Add(string name, object value)
        {
            if (String.IsNullOrEmpty(name)) throw new ArgumentException("A row field needs a name.", "name");
            if (!values.ContainsKey(name)) order.Add(name);
            values[name] = value;
        }

        public bool Has(string name)
        {
            return !String.IsNullOrEmpty(name) && values.ContainsKey(name);
        }

        public object Value(string name)
        {
            object value;
            return !String.IsNullOrEmpty(name) && values.TryGetValue(name, out value) ? value : null;
        }

        /// <summary>Text of a field, or null when it is absent. Matches the string casts the scripts used.</summary>
        public string Get(string name)
        {
            object value = Value(name);
            if (value == null) return null;
            return value as string ?? Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public DqixRow Copy()
        {
            DqixRow copy = new DqixRow();
            foreach (string name in order) copy.Add(name, values[name]);
            return copy;
        }

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            foreach (string name in order) yield return new KeyValuePair<string, object>(name, values[name]);
        }

        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }

        /// <summary>
        /// Reads a row from a dictionary, a POCO, or anything else that exposes named values.
        /// </summary>
        public static DqixRow From(object source)
        {
            if (source == null) return null;
            DqixRow existing = source as DqixRow;
            if (existing != null) return existing;

            IDictionary dictionary = source as IDictionary;
            if (dictionary != null)
            {
                DqixRow row = new DqixRow();
                foreach (DictionaryEntry entry in dictionary) row.Add(Convert.ToString(entry.Key, CultureInfo.InvariantCulture), entry.Value);
                return row;
            }

            IDictionary<string, object> generic = source as IDictionary<string, object>;
            if (generic != null) return new DqixRow(generic);

            DqixRow reflected = new DqixRow();
            foreach (PropertyInfo property in source.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length != 0) continue;
                reflected.Add(property.Name, property.GetValue(source, null));
            }
            foreach (FieldInfo field in source.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                reflected.Add(field.Name, field.GetValue(source));
            return reflected;
        }

        public static DqixRow[] FromMany(IEnumerable source)
        {
            if (source == null) return new DqixRow[0];
            List<DqixRow> rows = new List<DqixRow>();
            foreach (object item in source)
            {
                DqixRow row = From(item);
                if (row != null) rows.Add(row);
            }
            return rows.ToArray();
        }

        public override string ToString()
        {
            return "DqixRow(" + values.Count.ToString(CultureInfo.InvariantCulture) + " fields)";
        }
    }
}
