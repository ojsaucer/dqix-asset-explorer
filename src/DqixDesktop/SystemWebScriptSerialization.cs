using System;
using System.Text.Json.Serialization;

// The root tree is compiled unchanged by this project. A few files still name the .NET Framework
// serializer directly; this namespace gives them the same surface on .NET, backed by the port's
// Dqix.Data.DqixJsonSerializer, which already keeps the field-inclusion and date spelling that the
// PowerShell host produced. [ScriptIgnore] is a marker here: System.Text.Json cannot honour a foreign
// attribute, so a file that depends on it (DqixResearchStore.cs) is compiled from the port copy that
// uses [JsonIgnore] instead.
namespace System.Web.Script.Serialization
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
    public sealed class ScriptIgnoreAttribute : Attribute
    {
    }

    public class JavaScriptSerializer
    {
        readonly Dqix.Data.DqixJsonSerializer inner = new Dqix.Data.DqixJsonSerializer();

        public int MaxJsonLength
        {
            get { return inner.MaxJsonLength; }
            set { inner.MaxJsonLength = value; }
        }

        public int RecursionLimit
        {
            get { return inner.RecursionLimit; }
            set { inner.RecursionLimit = value; }
        }

        public string Serialize(object value) { return inner.Serialize(value); }

        public T Deserialize<T>(string input) { return inner.Deserialize<T>(input); }

        public object Deserialize(string input, Type type) { return inner.Deserialize(input, type); }

        public object DeserializeObject(string input) { return inner.DeserializeObject(input); }
    }
}
