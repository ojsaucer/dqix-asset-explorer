using System.Management.Automation;

namespace Dqix.Data
{
    // PowerShell scripts build rows as PSCustomObject values. The host compiles this adapter beside
    // the application's DqixRow so those values convert at the gate boundary; the app build never
    // references System.Management.Automation.
    public sealed partial class DqixRow
    {
        public DqixRowProperties Properties { get { return new DqixRowProperties(this); } }
        public static implicit operator DqixRow(PSObject source)
        {
            if (source == null) return null;
            DqixRow row = new DqixRow();
            foreach (PSPropertyInfo property in source.Properties)
            {
                try { row.Add(property.Name, property.Value); }
                catch (GetValueException) { row.Add(property.Name, null); }
            }
            return row;
        }
    }
    public sealed class DqixRowProperties
    {
        readonly DqixRow row;
        public DqixRowProperties(DqixRow source) { row = source; }
        public DqixRowProperty this[string name] { get { return new DqixRowProperty(row.Value(name)); } }
    }
    public sealed class DqixRowProperty
    {
        readonly object value;
        public DqixRowProperty(object source) { value = source; }
        public object Value { get { return value; } }
    }
}
