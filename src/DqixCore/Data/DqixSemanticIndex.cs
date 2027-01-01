// Read-only consumer of the v1 semantic index (SEMANTIC_INDEX\semantic-index.json).
//
// The index is optional: a missing, incomplete, stale or unsupported index is a normal
// state and every viewer keeps showing technical filenames. Every displayed friendly name
// is a verified in-game name from the index; inferred or ambiguous links never replace a
// resource identity. This file never writes to the workspace and never decodes assets.
//
// Contract: docs/workbench/semantic-index-consumer-contract-2026-12-26.md
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Dqix.Working
{
    /// <summary>How a viewer shows a resource that has a verified monster name.</summary>
    public enum DqixSemanticNameMode
    {
        Both = 0,
        InGame = 1,
        Technical = 2
    }

    public sealed class DqixSemanticName
    {
        public string Language = "";
        public string Name = "";
        public string Kind = "";
        public string Confidence = "";
        public string EvidenceSource = "";
        public string EvidenceRecord = "";
        public string EvidenceNote = "";
    }

    public sealed class DqixSemanticResource
    {
        public string ResourceId = "";
        public string RelativePath = "";
        public string Family = "";
        public string Role = "";
        public string Confidence = "";
        public string EvidenceSource = "";
        public string EvidenceRecord = "";
        public string EvidenceNote = "";
    }

    public sealed class DqixSemanticRelationship
    {
        public string Type = "";
        public string TargetResourceId = "";
        public string TargetEntityId = "";
        public string Confidence = "";
        public string EvidenceSource = "";
        public string EvidenceRecord = "";
        public string EvidenceNote = "";
    }

    /// <summary>One additive monster gameplay value, with its table/offset/state provenance.</summary>
    public sealed class DqixSemanticField
    {
        public object Value;
        public string Type = "", Unit = "", State = "", DisplayValue = "";
        public string SourceTable = "", Offset = "", InternalIdJoin = "", ProvenanceNote = "";
    }

    public sealed class DqixSemanticEntity
    {
        public string EntityId = "";
        public string EntityType = "";
        public readonly List<DqixSemanticName> Names = new List<DqixSemanticName>();
        public readonly List<DqixSemanticResource> Resources = new List<DqixSemanticResource>();
        public readonly List<DqixSemanticRelationship> Relationships = new List<DqixSemanticRelationship>();
        public readonly Dictionary<string, DqixSemanticField> MonsterDataFields = new Dictionary<string, DqixSemanticField>(StringComparer.Ordinal);
        public string ModelCode = "";
        public string RenderingSupport;
        public string ExportSupport;
        public int? MonsterNumber, BestiaryNumber, Family, Level, Hp, Mp, Attack, Defense, Agility, Experience, Gold;
        public int? ItemId, EquipmentId, EquipmentEntryIndex;
        public string Category = "", CategoryLetter = "", WeaponType = "", WeaponTypeConfidence = "", ModelAvailability = "", SharedModelGroup = "";
        public readonly List<int> SharedModelItemIds = new List<int>();
        public string IconResourceId = "", IconRelativePath = "", IconMember = "", IconConfidence = "";
        // Generator 1.2 section 6 metadata. Every key is additive: an older index leaves these at their
        // defaults and every reader path still works.
        public string TechnicalFilename = "", TechnicalFilenameConfidence = "", TechnicalFilenameStatus = "", TechnicalFilenameReason = "";
        public string SharedModelGroupConfidence = "";
        public int? Price;
        public string PriceConfidence = "", PriceStatus = "", SellPriceStatus = "", UsedByWordRaw = "";
        public int? SellPrice;
        public bool HasVocationCompatibility; public int? VocationCompatibilityMask;
        public readonly List<string> VocationCompatibilityVocations = new List<string>();
        public string VocationCompatibilityStatus = "", VocationCompatibilityConfidence = "", VocationCompatibilityReason = "";
        public bool HasCharacterRestrictions;
        public bool? CharacterRestrictionsMaleAllowed, CharacterRestrictionsFemaleAllowed, CharacterRestrictionsProtagonistOnly, CharacterRestrictionsSexLocked;
        public string CharacterRestriction = "", CharacterRestrictionsStatus = "", CharacterRestrictionsConfidence = "";
        public string CategoryConfidence = "";
        public bool IsEquipment { get { return String.Equals(EntityType, "equipment", StringComparison.OrdinalIgnoreCase); } }
        public bool IsItem { get { return String.Equals(EntityType, "item", StringComparison.OrdinalIgnoreCase); } }
        /// <summary>Shared model group when recorded, otherwise the model code / model filename stem.</summary>
        public string ModelGroupValue { get { return !String.IsNullOrEmpty(SharedModelGroup) ? SharedModelGroup : ModelCode; } }
        public int? GeometryComplexity, TextureCount, AnimationCount, VariantCount, SharedModelMonsterCount;
        public int? VertexCount, PolygonCount, TriangleCount, QuadCount, MaterialCount, BoundTextureCount;
        public bool? Metal;
        public readonly List<int> MonsterListNumbers = new List<int>();
        public readonly List<int> SharedModelMonsterNumbers = new List<int>();
        public readonly List<int> SameBestiaryMonsterNumbers = new List<int>();
        public readonly List<string> UnresolvedRelationships = new List<string>();
        internal string SearchTextCache;
        internal string TechnicalCache;

        /// <summary>The model member filename (for example z000a.nsbmd), or the entity id when no model exists.</summary>
        public string TechnicalName
        {
            get
            {
                if (TechnicalCache != null) return TechnicalCache;
                string name = "";
                DqixSemanticResource model = FindResourceByRole("model");
                if (model != null) name = FileNameOf(model.RelativePath);
                if (name.Length == 0)
                {
                    DqixSemanticResource package = FindResourceByRole("model-package");
                    if (package != null) name = FileNameOf(package.RelativePath);
                }
                if (name.Length == 0 && !String.IsNullOrEmpty(IconMember)) name = IconMember;
                if (name.Length == 0)
                    foreach (DqixSemanticResource resource in Resources)
                    {
                        if (resource.Role != null && resource.Role.EndsWith("-table", StringComparison.OrdinalIgnoreCase)) continue;
                        string file = FileNameOf(resource.RelativePath);
                        if (file.Length > 0) { name = file; break; }
                    }
                if (name.Length == 0) name = EntityId;
                TechnicalCache = name;
                return name;
            }
        }

        public DqixSemanticResource FindResourceByRole(string role)
        {
            foreach (DqixSemanticResource resource in Resources)
                if (String.Equals(resource.Role, role, StringComparison.OrdinalIgnoreCase)) return resource;
            return null;
        }

        public DqixSemanticResource FindResourceById(string resourceId)
        {
            if (String.IsNullOrEmpty(resourceId)) return null;
            foreach (DqixSemanticResource resource in Resources)
                if (String.Equals(resource.ResourceId, resourceId, StringComparison.Ordinal)) return resource;
            return null;
        }

        public string FirstVerifiedName(string language)
        {
            string wanted = String.IsNullOrEmpty(language) ? "en" : language;
            foreach (DqixSemanticName name in Names)
            {
                if (!String.Equals(name.Confidence, "verified", StringComparison.OrdinalIgnoreCase)) continue;
                if (!String.Equals(name.Kind, "in-game", StringComparison.OrdinalIgnoreCase)) continue;
                if (!String.Equals(name.Language, wanted, StringComparison.OrdinalIgnoreCase)) continue;
                if (!String.IsNullOrEmpty(name.Name)) return name.Name;
            }
            return "";
        }

        public bool HasVerifiedName
        {
            get
            {
                foreach (DqixSemanticName name in Names)
                    if (String.Equals(name.Confidence, "verified", StringComparison.OrdinalIgnoreCase) && !String.IsNullOrEmpty(name.Name)) return true;
                return false;
            }
        }

        // Real index paths join container members with '!' (file.gp2!pack.mon!model.nsbmd) as well as '/'.
        public static string FileNameOf(string relativePath)
        {
            if (String.IsNullOrEmpty(relativePath)) return "";
            string path = relativePath.Replace('\\', '/');
            int slash = path.LastIndexOfAny(new char[] { '/', '!' });
            return slash >= 0 ? path.Substring(slash + 1) : path;
        }
    }

    /// <summary>One navigable related item shown for a monster in the related-resources list.</summary>
    public sealed class DqixMonsterRelatedItem
    {
        public string Kind = "";
        public string ResourceId = "";
        public string Label = "";
        public string Confidence = "";
        public string Detail = "";
        public string TargetEntityId = "";
    }

    public sealed class DqixSemanticIndex
    {
        public const string StatusLoaded = "loaded";
        public const string StatusMissing = "missing";
        public const string StatusIncomplete = "incomplete";
        public const string StatusStale = "stale";
        public const string StatusUnsupported = "unsupported";
        public const string ManifestFileName = "semantic-index.manifest.json";
        public const string IndexFileName = "semantic-index.json";
        public const string FolderName = "SEMANTIC_INDEX";

        public string Status = StatusMissing;
        public string StatusMessage = "";
        public string Directory = "";
        public string RomSha256 = "";
        public string SourceFingerprint = "";
        public string Generator = "";
        public readonly List<DqixSemanticEntity> Entities = new List<DqixSemanticEntity>();
        readonly Dictionary<string, DqixSemanticEntity> byId = new Dictionary<string, DqixSemanticEntity>(StringComparer.Ordinal);
        readonly Dictionary<string, List<DqixSemanticEntity>> byResource = new Dictionary<string, List<DqixSemanticEntity>>(StringComparer.Ordinal);
        Dictionary<string, string> resourceSearchText;

        // Roles that identify the monster on a resource row. Data tables (name-table, list-table)
        // and gameplay records are shared by all monsters, so they never carry a monster name.
        static readonly string[] NamingRoles = new string[]
        {
            "model", "embedded-texture", "skeletal-animation", "colour-animation", "material-animation",
            "animation-package", "model-package", "icon"
        };
        // Roles whose resource rows carry linked entity names and ids in search text.
        static readonly string[] SearchRoles = new string[]
        {
            "model", "embedded-texture", "external-texture", "texture", "skeletal-animation",
            "colour-animation", "material-animation", "animation-package", "model-package", "icon", "shared-visual-asset"
        };

        public bool IsLoaded { get { return Status == StatusLoaded; } }
        public int EntityCount { get { return Entities.Count; } }

        static DqixSemanticIndex Empty(string status, string message)
        {
            return new DqixSemanticIndex { Status = status, StatusMessage = message ?? "" };
        }

        /// <summary>Loads the index from &lt;preparedBuild&gt;\SEMANTIC_INDEX. Never throws for absent or bad files.</summary>
        public static DqixSemanticIndex Load(string preparedBuild, string romSha256)
        {
            if (String.IsNullOrWhiteSpace(preparedBuild)) return Empty(StatusMissing, "No prepared workspace is attached.");
            try { return LoadFromDirectory(Path.Combine(preparedBuild, FolderName), romSha256); }
            catch (Exception error) { return Empty(StatusIncomplete, "Semantic index not loaded: " + error.Message); }
        }

        public static DqixSemanticIndex LoadFromDirectory(string directory, string romSha256)
        {
            if (String.IsNullOrWhiteSpace(directory)) return Empty(StatusMissing, "No semantic index folder was given.");
            string dir = Path.GetFullPath(directory);
            string manifestPath = Path.Combine(dir, ManifestFileName);
            string indexPath = Path.Combine(dir, IndexFileName);
            if (!File.Exists(manifestPath)) return Empty(StatusMissing, "No verified semantic index: " + ManifestFileName + " is not present. Technical filenames stay in use.");
            if (!File.Exists(indexPath)) return Empty(StatusMissing, "No verified semantic index: " + IndexFileName + " is not present. Technical filenames stay in use.");

            string expectedRom = (romSha256 ?? "").Trim();
            if (expectedRom.Length == 0)
            {
                string checkpoint = Path.Combine(Path.Combine(dir, ".."), "checkpoint", "viewer-checkpoint.json");
                expectedRom = ReadCheckpointRomSha(checkpoint);
                if (expectedRom.Length == 0)
                    return Result(dir, StatusStale, "Semantic index not loaded: the workspace ROM hash is not available to verify the index.");
            }

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = Int32.MaxValue;
            Dictionary<string, object> manifest;
            try { manifest = serializer.DeserializeObject(File.ReadAllText(manifestPath, Encoding.UTF8)) as Dictionary<string, object>; }
            catch (Exception error) { return Result(dir, StatusIncomplete, "Semantic index manifest is not valid JSON: " + error.Message); }
            if (manifest == null) return Result(dir, StatusIncomplete, "Semantic index manifest is not a JSON object.");

            string kind = Text(manifest, "Kind");
            int? schema = Int(manifest, "SchemaVersion");
            if (!String.Equals(kind, "dqix-semantic-index-manifest", StringComparison.Ordinal) || !schema.HasValue || schema.Value != 1)
                return Result(dir, StatusUnsupported, "Semantic index schema is not supported (Kind '" + kind + "', SchemaVersion " + (schema.HasValue ? schema.Value.ToString(CultureInfo.InvariantCulture) : "missing") + ").");

            string manifestStatus = Text(manifest, "Status");
            if (!String.Equals(manifestStatus, "complete", StringComparison.OrdinalIgnoreCase))
                return Result(dir, StatusIncomplete, "Semantic index is incomplete (" + ManifestFileName + " Status=" + (manifestStatus.Length == 0 ? "missing" : manifestStatus) + "). Technical filenames stay in use.");

            string manifestRom = Text(manifest, "RomSHA256");
            if (!String.Equals(manifestRom, expectedRom, StringComparison.OrdinalIgnoreCase))
                return Result(dir, StatusStale, "Semantic index is stale: it was built for a different ROM hash.");

            Dictionary<string, object> output = Obj(manifest, "Output");
            string outputSha = output == null ? "" : Text(output, "SHA256");
            if (outputSha.Length == 0)
                return Result(dir, StatusIncomplete, "Semantic index manifest does not record the output SHA-256.");
            string actualSha;
            long actualBytes;
            try { HashFile(indexPath, out actualSha, out actualBytes); }
            catch (Exception error) { return Result(dir, StatusIncomplete, "Semantic index file could not be read: " + error.Message); }
            if (!String.Equals(outputSha, actualSha, StringComparison.OrdinalIgnoreCase))
                return Result(dir, StatusIncomplete, "Semantic index does not match its manifest output hash. Technical filenames stay in use.");
            long? outputBytes = Long(output, "Bytes");
            if (outputBytes.HasValue && outputBytes.Value != actualBytes)
                return Result(dir, StatusIncomplete, "Semantic index size does not match its manifest.");
            if (expectedRom.Length > 0 && !String.Equals(manifestRom, expectedRom, StringComparison.OrdinalIgnoreCase))
                return Result(dir, StatusStale, "Semantic index is stale: it was built for a different ROM hash.");

            Dictionary<string, object> root;
            try { root = serializer.DeserializeObject(File.ReadAllText(indexPath, Encoding.UTF8)) as Dictionary<string, object>; }
            catch (Exception error) { return Result(dir, StatusIncomplete, "Semantic index is not valid JSON: " + error.Message); }
            if (root == null) return Result(dir, StatusIncomplete, "Semantic index is not a JSON object.");
            if (!String.Equals(Text(root, "Kind"), "dqix-semantic-index", StringComparison.Ordinal))
                return Result(dir, StatusUnsupported, "Semantic index Kind is not dqix-semantic-index.");
            int? rootSchema = Int(root, "SchemaVersion");
            if (!rootSchema.HasValue || rootSchema.Value != 1)
                return Result(dir, StatusUnsupported, "Semantic index SchemaVersion is not 1.");
            string rootRom = Text(root, "RomSHA256");
            if (!String.Equals(rootRom, expectedRom, StringComparison.OrdinalIgnoreCase))
                return Result(dir, StatusStale, "Semantic index is stale: its RomSHA256 does not match the workspace.");

            DqixSemanticIndex index = new DqixSemanticIndex();
            index.Status = StatusLoaded;
            index.StatusMessage = "Verified semantic index loaded: " + (manifestStatus.Length == 0 ? "complete" : manifestStatus) + ".";
            index.Directory = dir;
            index.RomSha256 = rootRom;
            index.SourceFingerprint = Text(manifest, "SourceFingerprint");
            index.Generator = Text(manifest, "Generator");
            object[] entities = Arr(root, "Entities");
            if (entities != null)
            {
                foreach (object raw in entities)
                {
                    Dictionary<string, object> item = raw as Dictionary<string, object>;
                    if (item == null) continue;
                    DqixSemanticEntity entity = ReadEntity(item);
                    if (entity.EntityId.Length == 0) continue;
                    if (index.byId.ContainsKey(entity.EntityId)) continue;
                    index.Entities.Add(entity);
                    index.byId.Add(entity.EntityId, entity);
                    foreach (DqixSemanticResource resource in entity.Resources)
                    {
                        if (resource.ResourceId.Length == 0) continue;
                        List<DqixSemanticEntity> list;
                        if (!index.byResource.TryGetValue(resource.ResourceId, out list)) { list = new List<DqixSemanticEntity>(); index.byResource.Add(resource.ResourceId, list); }
                        if (!list.Contains(entity)) list.Add(entity);
                    }
                }
            }
            index.Entities.Sort(delegate(DqixSemanticEntity a, DqixSemanticEntity b) { return String.CompareOrdinal(a.EntityId, b.EntityId); });
            return index;
        }

        static DqixSemanticIndex Result(string dir, string status, string message)
        {
            return new DqixSemanticIndex { Status = status, StatusMessage = message, Directory = dir ?? "" };
        }

        static string ReadCheckpointRomSha(string path)
        {
            try
            {
                if (!File.Exists(path)) return "";
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> checkpoint = serializer.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                return checkpoint == null ? "" : Text(checkpoint, "RomSHA256").Trim();
            }
            catch (Exception) { return ""; }
        }

        static void HashFile(string path, out string sha, out long bytes)
        {
            using (SHA256 algorithm = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                bytes = stream.Length;
                byte[] hash = algorithm.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                sha = text.ToString();
            }
        }

        // ---------------------------------------------------------------- typed JSON helpers

        static Dictionary<string, object> Obj(Dictionary<string, object> map, string key)
        {
            object value;
            return map != null && map.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }

        static object[] Arr(Dictionary<string, object> map, string key)
        {
            object value;
            if (map == null || !map.TryGetValue(key, out value)) return null;
            object[] array = value as object[];
            if (array != null) return array;
            List<object> list = value as List<object>;
            return list == null ? null : list.ToArray();
        }

        static string Text(Dictionary<string, object> map, string key)
        {
            object value;
            if (map == null || !map.TryGetValue(key, out value) || value == null) return "";
            string text = value as string;
            if (text != null) return text;
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        static int? Int(Dictionary<string, object> map, string key)
        {
            object value;
            if (map == null || !map.TryGetValue(key, out value) || value == null) return null;
            if (value is int) return (int)value;
            if (value is long) return checked((int)(long)value);
            if (value is decimal) return (int)(decimal)value;
            if (value is double) return (int)(double)value;
            string text = value as string;
            int parsed;
            if (text != null && Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
            return null;
        }

        static long? Long(Dictionary<string, object> map, string key)
        {
            object value;
            if (map == null || !map.TryGetValue(key, out value) || value == null) return null;
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            if (value is decimal) return (long)(decimal)value;
            if (value is double) return (long)(double)value;
            long parsed;
            string text = value as string;
            if (text != null && Int64.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
            return null;
        }

        static bool? Bool(Dictionary<string, object> map, string key)
        {
            object value;
            if (map == null || !map.TryGetValue(key, out value) || value == null) return null;
            if (value is bool) return (bool)value;
            return null;
        }

        static void ReadEvidence(Dictionary<string, object> map, out string source, out string record, out string note)
        {
            Dictionary<string, object> evidence = Obj(map, "Evidence");
            source = evidence == null ? "" : Text(evidence, "Source");
            record = evidence == null ? "" : Text(evidence, "Record");
            note = evidence == null ? "" : Text(evidence, "Note");
        }

        static List<int> IntList(Dictionary<string, object> map, string key)
        {
            List<int> result = new List<int>();
            object[] array = Arr(map, key);
            if (array == null) return result;
            foreach (object item in array)
            {
                if (item is int) result.Add((int)item);
                else if (item is long) result.Add((int)(long)item);
                else if (item is decimal) result.Add((int)(decimal)item);
                else if (item is double) result.Add((int)(double)item);
            }
            return result;
        }

        static DqixSemanticEntity ReadEntity(Dictionary<string, object> map)
        {
            DqixSemanticEntity entity = new DqixSemanticEntity();
            entity.EntityId = Text(map, "EntityId");
            entity.EntityType = Text(map, "EntityType");
            object[] names = Arr(map, "Names");
            if (names != null)
            {
                foreach (object raw in names)
                {
                    Dictionary<string, object> item = raw as Dictionary<string, object>;
                    if (item == null) continue;
                    DqixSemanticName name = new DqixSemanticName();
                    name.Language = Text(item, "Language");
                    name.Name = Text(item, "Name");
                    name.Kind = Text(item, "Kind");
                    name.Confidence = Text(item, "Confidence");
                    ReadEvidence(item, out name.EvidenceSource, out name.EvidenceRecord, out name.EvidenceNote);
                    entity.Names.Add(name);
                }
            }
            object[] resources = Arr(map, "Resources");
            if (resources != null)
            {
                foreach (object raw in resources)
                {
                    Dictionary<string, object> item = raw as Dictionary<string, object>;
                    if (item == null) continue;
                    DqixSemanticResource resource = new DqixSemanticResource();
                    resource.ResourceId = Text(item, "ResourceId");
                    resource.RelativePath = Text(item, "RelativePath");
                    resource.Family = Text(item, "Family");
                    resource.Role = Text(item, "Role");
                    resource.Confidence = Text(item, "Confidence");
                    ReadEvidence(item, out resource.EvidenceSource, out resource.EvidenceRecord, out resource.EvidenceNote);
                    entity.Resources.Add(resource);
                }
            }
            object[] relationships = Arr(map, "Relationships");
            if (relationships != null)
            {
                foreach (object raw in relationships)
                {
                    Dictionary<string, object> item = raw as Dictionary<string, object>;
                    if (item == null) continue;
                    DqixSemanticRelationship relationship = new DqixSemanticRelationship();
                    relationship.Type = Text(item, "Type");
                    relationship.TargetResourceId = Text(item, "TargetResourceId");
                    relationship.TargetEntityId = Text(item, "TargetEntityId");
                    relationship.Confidence = Text(item, "Confidence");
                    ReadEvidence(item, out relationship.EvidenceSource, out relationship.EvidenceRecord, out relationship.EvidenceNote);
                    entity.Relationships.Add(relationship);
                }
            }
            Dictionary<string, object> internalMap = Obj(map, "Internal");
            entity.MonsterNumber = Int(internalMap, "MonsterNumber");
            entity.BestiaryNumber = Int(internalMap, "BestiaryNumber");
            entity.ItemId = Int(internalMap, "ItemId");
            entity.EquipmentId = Int(internalMap, "EquipmentId");
            entity.EquipmentEntryIndex = Int(internalMap, "EquipmentEntryIndex");

            Dictionary<string, object> metadata = Obj(map, "Metadata");
            Dictionary<string, object> monsterData = Obj(map, "MonsterData");
            Dictionary<string, object> monsterFields = Obj(monsterData, "Fields");
            if (monsterFields != null)
            {
                foreach (KeyValuePair<string, object> pair in monsterFields)
                {
                    Dictionary<string, object> rawField = pair.Value as Dictionary<string, object>;
                    if (rawField == null) continue;
                    Dictionary<string, object> provenance = Obj(rawField, "Provenance");
                    DqixSemanticField field = new DqixSemanticField();
                    rawField.TryGetValue("Value", out field.Value);
                    field.Type = Text(rawField, "Type");
                    field.Unit = Text(rawField, "Unit");
                    field.State = Text(rawField, "State");
                    field.DisplayValue = Text(rawField, "DisplayValue");
                    field.SourceTable = Text(provenance, "SourceTable");
                    field.Offset = Text(provenance, "Offset");
                    field.InternalIdJoin = Text(provenance, "InternalIdJoin");
                    field.ProvenanceNote = Text(provenance, "Note");
                    entity.MonsterDataFields[pair.Key] = field;
                }
            }
            entity.Family = Int(metadata, "Family");
            entity.Level = Int(metadata, "Level");
            entity.Hp = Int(metadata, "Hp");
            entity.Mp = Int(metadata, "Mp");
            entity.Attack = Int(metadata, "Attack");
            entity.Defense = Int(metadata, "Defense");
            entity.Agility = Int(metadata, "Agility");
            entity.Experience = Int(metadata, "Experience");
            entity.Gold = Int(metadata, "Gold");
            entity.Metal = Bool(metadata, "Metal");
            entity.GeometryComplexity = Int(metadata, "GeometryComplexity");
            entity.TextureCount = Int(metadata, "TextureCount");
            entity.AnimationCount = Int(metadata, "AnimationCount");
            entity.VariantCount = Int(metadata, "VariantCount");
            entity.SharedModelMonsterCount = Int(metadata, "SharedModelMonsterCount");
            entity.RenderingSupport = NullableText(metadata, "RenderingSupport");
            entity.ExportSupport = NullableText(metadata, "ExportSupport");
            entity.ModelCode = Text(metadata, "SharedModelGroup");
            entity.Category = Text(metadata, "Category");
            entity.CategoryLetter = Text(metadata, "CategoryLetter");
            entity.CategoryConfidence = Text(metadata, "CategoryConfidence");
            entity.WeaponType = Text(metadata, "WeaponType");
            entity.WeaponTypeConfidence = Text(metadata, "WeaponTypeConfidence");
            entity.ModelAvailability = Text(metadata, "ModelAvailability");
            entity.SharedModelGroup = Text(metadata, "SharedModelGroup");
            entity.TechnicalFilename = Text(metadata, "TechnicalFilename");
            entity.TechnicalFilenameConfidence = Text(metadata, "TechnicalFilenameConfidence");
            entity.TechnicalFilenameStatus = Text(metadata, "TechnicalFilenameStatus");
            entity.TechnicalFilenameReason = Text(metadata, "TechnicalFilenameReason");
            entity.SharedModelGroupConfidence = Text(metadata, "SharedModelGroupConfidence");
            entity.Price = Int(metadata, "Price");
            entity.PriceConfidence = Text(metadata, "PriceConfidence");
            entity.PriceStatus = Text(metadata, "PriceStatus");
            entity.SellPrice = Int(metadata, "SellPrice");
            entity.SellPriceStatus = Text(metadata, "SellPriceStatus");
            entity.UsedByWordRaw = Text(metadata, "UsedByWordRaw");
            entity.VocationCompatibilityStatus = Text(metadata, "VocationCompatibilityStatus");
            entity.VocationCompatibilityConfidence = Text(metadata, "VocationCompatibilityConfidence");
            entity.VocationCompatibilityReason = Text(metadata, "VocationCompatibilityReason");
            Dictionary<string, object> vocationCompatibility = Obj(metadata, "VocationCompatibility");
            if (vocationCompatibility != null)
            {
                entity.HasVocationCompatibility = true;
                entity.VocationCompatibilityMask = Int(vocationCompatibility, "Mask");
                if (entity.VocationCompatibilityConfidence.Length == 0) entity.VocationCompatibilityConfidence = Text(vocationCompatibility, "Confidence");
                if (entity.VocationCompatibilityStatus.Length == 0) entity.VocationCompatibilityStatus = entity.VocationCompatibilityConfidence;
                object[] vocations = Arr(vocationCompatibility, "Vocations");
                if (vocations != null)
                    foreach (object item in vocations) { string value = item as string; if (!String.IsNullOrEmpty(value)) entity.VocationCompatibilityVocations.Add(value); }
            }
            entity.CharacterRestrictionsStatus = Text(metadata, "CharacterRestrictionsStatus");
            entity.CharacterRestrictionsConfidence = Text(metadata, "CharacterRestrictionsConfidence");
            Dictionary<string, object> restrictions = Obj(metadata, "CharacterRestrictions");
            if (restrictions != null)
            {
                entity.HasCharacterRestrictions = true;
                entity.CharacterRestrictionsMaleAllowed = Bool(restrictions, "MaleAllowed");
                entity.CharacterRestrictionsFemaleAllowed = Bool(restrictions, "FemaleAllowed");
                entity.CharacterRestrictionsProtagonistOnly = Bool(restrictions, "ProtagonistOnly");
                entity.CharacterRestrictionsSexLocked = Bool(restrictions, "SexLockNotLiftedByAccessory18048");
                entity.CharacterRestriction = Text(restrictions, "Restriction");
                if (entity.CharacterRestrictionsConfidence.Length == 0) entity.CharacterRestrictionsConfidence = Text(restrictions, "Confidence");
                if (entity.CharacterRestrictionsStatus.Length == 0) entity.CharacterRestrictionsStatus = entity.CharacterRestrictionsConfidence;
            }
            entity.ItemId = entity.ItemId ?? Int(metadata, "ItemId");
            entity.SharedModelItemIds.AddRange(IntList(metadata, "SharedModelItemIds"));
            Dictionary<string, object> itemIcon = Obj(metadata, "ItemIcon");
            if (itemIcon != null)
            {
                entity.IconResourceId = Text(itemIcon, "ResourceId");
                entity.IconRelativePath = Text(itemIcon, "RelativePath");
                entity.IconMember = Text(itemIcon, "Member");
                entity.IconConfidence = Text(itemIcon, "Confidence");
            }
            Dictionary<string, object> geometry = Obj(metadata, "Geometry");
            if (geometry != null)
            {
                entity.VertexCount = Int(geometry, "VertexCount");
                entity.PolygonCount = Int(geometry, "PolygonCount");
                entity.TriangleCount = Int(geometry, "TriangleCount");
                entity.QuadCount = Int(geometry, "QuadCount");
                entity.MaterialCount = Int(geometry, "MaterialCount");
                entity.BoundTextureCount = Int(geometry, "BoundTextureCount");
                if (entity.ModelCode.Length == 0) entity.ModelCode = Text(geometry, "ModelName");
            }
            if (entity.ModelCode.Length == 0 && entity.Resources.Count > 0)
            {
                                DqixSemanticResource model = entity.FindResourceByRole("model");
                string file = model == null ? "" : DqixSemanticEntity.FileNameOf(model.RelativePath);
                int dot = file.IndexOf('.');
                if (dot > 0) entity.ModelCode = file.Substring(0, dot);
            }
            if (entity.IconResourceId.Length == 0)
                foreach (DqixSemanticResource iconResource in entity.Resources)
                    if (String.Equals(iconResource.Role, "icon", StringComparison.OrdinalIgnoreCase))
                    {
                        entity.IconResourceId = iconResource.ResourceId; entity.IconRelativePath = iconResource.RelativePath;
                        entity.IconMember = DqixSemanticEntity.FileNameOf(iconResource.RelativePath); entity.IconConfidence = iconResource.Confidence;
                        break;
                    }
            entity.MonsterListNumbers.AddRange(IntList(metadata, "MonsterListNumbers"));
            entity.SharedModelMonsterNumbers.AddRange(IntList(metadata, "SharedModelMonsterNumbers"));
            entity.SameBestiaryMonsterNumbers.AddRange(IntList(metadata, "SameBestiaryMonsterNumbers"));
            object[] unresolved = Arr(metadata, "UnresolvedRelationships");
            if (unresolved != null)
                foreach (object item in unresolved) { string text = item as string; if (!String.IsNullOrEmpty(text)) entity.UnresolvedRelationships.Add(text); }
            return entity;
        }

        static string NullableText(Dictionary<string, object> map, string key)
        {
            object value;
            if (map == null || !map.TryGetValue(key, out value) || value == null) return null;
            return value as string ?? Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- lookups and names

        public bool TryGet(string entityId, out DqixSemanticEntity entity)
        {
            entity = null;
            return !String.IsNullOrEmpty(entityId) && byId.TryGetValue(entityId, out entity);
        }

        public DqixSemanticEntity Get(string entityId)
        {
            DqixSemanticEntity entity;
            return TryGet(entityId, out entity) ? entity : null;
        }

        public IList<DqixSemanticEntity> TryGetByResourceId(string resourceId)
        {
            List<DqixSemanticEntity> list;
            if (String.IsNullOrEmpty(resourceId) || !byResource.TryGetValue(resourceId, out list)) return new List<DqixSemanticEntity>();
            return list;
        }

        public IEnumerable<DqixSemanticEntity> ByType(string entityType)
        {
            string wanted = entityType ?? "";
            foreach (DqixSemanticEntity entity in Entities)
                if (String.Equals(entity.EntityType, wanted, StringComparison.OrdinalIgnoreCase)) yield return entity;
        }

        static bool IsNamingRole(string role)
        {
            foreach (string known in NamingRoles) if (String.Equals(role, known, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool IsSearchRole(string role)
        {
            foreach (string known in SearchRoles) if (String.Equals(role, known, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Entities whose model, package, embedded textures or animations use this resource id.</summary>
        public IList<DqixSemanticEntity> NameEntitiesForResource(string resourceId)
        {
            List<DqixSemanticEntity> result = new List<DqixSemanticEntity>();
            if (String.IsNullOrEmpty(resourceId)) return result;
            List<DqixSemanticEntity> all;
            if (!byResource.TryGetValue(resourceId, out all)) return result;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (DqixSemanticEntity entity in all)
            {
                bool naming = false;
                foreach (DqixSemanticResource resource in entity.Resources)
                {
                    if (!String.Equals(resource.ResourceId, resourceId, StringComparison.Ordinal)) continue;
                    if (IsNamingRole(resource.Role)) { naming = true; break; }
                }
                if (naming && seen.Add(entity.EntityId)) result.Add(entity);
            }
            return result;
        }

        /// <summary>The verified in-game name for one language; empty when none exists.</summary>
        public string VerifiedName(DqixSemanticEntity entity, string language)
        {
            return entity == null ? "" : entity.FirstVerifiedName(language);
        }

        /// <summary>
        /// Display strings per the contract: Both (friendly first, technical second), InGame or
        /// Technical. Where no verified name exists every mode keeps the technical filename.
        /// </summary>
        public IList<string> DisplayNames(DqixSemanticEntity entity, string language, DqixSemanticNameMode mode)
        {
            List<string> result = new List<string>();
            if (entity == null) return result;
            string friendly = VerifiedName(entity, language);
            string technical = entity.TechnicalName;
            if (friendly.Length == 0) { result.Add(technical); return result; }
            if (mode == DqixSemanticNameMode.Technical) { result.Add(technical); return result; }
            if (mode == DqixSemanticNameMode.InGame) { result.Add(friendly); return result; }
            result.Add(friendly);
            result.Add(technical);
            return result;
        }

        /// <summary>One-line row label for a monster in the given display mode.</summary>
        public string EntityLabel(DqixSemanticEntity entity, string language, DqixSemanticNameMode mode)
        {
            if (entity == null) return "";
            string friendly = VerifiedName(entity, language);
            string technical = entity.TechnicalName;
            if (friendly.Length == 0 || mode == DqixSemanticNameMode.Technical) return technical;
            if (mode == DqixSemanticNameMode.InGame) return friendly;
            return friendly + "  \u2014  " + technical;
        }

        /// <summary>Distinct verified in-game names for a resource row (empty when none exists).</summary>
        public string ResourceDisplayName(string resourceId, string language)
        {
            List<string> names = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixSemanticEntity entity in NameEntitiesForResource(resourceId))
            {
                string name = VerifiedName(entity, language);
                if (name.Length > 0 && seen.Add(name)) names.Add(name);
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return String.Join(", ", names.ToArray());
        }

        /// <summary>All entities linked to a resource for naming or related navigation, named first.</summary>
        public string RelatedEntitySummary(string resourceId, string language, DqixSemanticNameMode mode)
        {
            List<string> parts = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixSemanticEntity entity in NameEntitiesForResource(resourceId))
            {
                string label = EntityLabel(entity, language, mode);
                if (seen.Add(entity.EntityId)) parts.Add(label + " [" + entity.EntityId + "]");
            }
            parts.Sort(StringComparer.OrdinalIgnoreCase);
            return String.Join("; ", parts.ToArray());
        }

        /// <summary>Search text for an entity: verified names in every language, ids, model code and filenames.</summary>
        public string EntitySearchText(DqixSemanticEntity entity)
        {
            if (entity == null) return "";
            if (entity.SearchTextCache != null) return entity.SearchTextCache;
            StringBuilder text = new StringBuilder();
            text.Append(entity.EntityId).Append('\n');
            if (!entity.HasVerifiedName) text.Append("no verified name\n");
            foreach (DqixSemanticName name in entity.Names)
            {
                if (!String.Equals(name.Confidence, "verified", StringComparison.OrdinalIgnoreCase)) continue;
                if (String.IsNullOrEmpty(name.Name)) continue;
                text.Append(name.Name).Append('\n');
            }
            if (entity.MonsterNumber.HasValue)
            {
                int number = entity.MonsterNumber.Value;
                text.Append(number.ToString(CultureInfo.InvariantCulture)).Append('\n');
                text.Append("monster ").Append(number.ToString(CultureInfo.InvariantCulture)).Append('\n');
                text.Append("monster:").Append(number.ToString("D4", CultureInfo.InvariantCulture)).Append('\n');
            }
            if (entity.BestiaryNumber.HasValue) text.Append("bestiary ").Append(entity.BestiaryNumber.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            if (!String.IsNullOrEmpty(entity.ModelCode)) text.Append(entity.ModelCode).Append('\n');
            text.Append(entity.TechnicalName).Append('\n');
            DqixSemanticResource package = entity.FindResourceByRole("model-package");
            if (package != null) text.Append(DqixSemanticEntity.FileNameOf(package.RelativePath)).Append('\n');
            if (entity.ItemId.HasValue)
            {
                string number = entity.ItemId.Value.ToString(CultureInfo.InvariantCulture);
                text.Append(number).Append('\n').Append("item ").Append(number).Append('\n');
            }
            if (entity.EquipmentId.HasValue) text.Append("equipment ").Append(entity.EquipmentId.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            if (!String.IsNullOrEmpty(entity.Category) && DqixEquipmentItemBrowserModel.IsVerifiedConfidence(entity.CategoryConfidence)) text.Append(entity.Category).Append('\n');
            // Inferred or unresolved metadata never widens the search filter.
            if (!String.IsNullOrEmpty(entity.WeaponType) && DqixEquipmentItemBrowserModel.IsVerifiedConfidence(entity.WeaponTypeConfidence)) text.Append(entity.WeaponType).Append('\n');
            if (String.Equals(entity.ModelAvailability, "verified", StringComparison.OrdinalIgnoreCase)) text.Append(entity.ModelAvailability).Append('\n');
            if (!String.IsNullOrEmpty(entity.SharedModelGroup) && DqixEquipmentItemBrowserModel.IsVerifiedConfidence(entity.SharedModelGroupConfidence)) text.Append(entity.SharedModelGroup).Append('\n');
            foreach (DqixSemanticResource resource in entity.Resources)
            {
                string role = resource.Role ?? "";
                if (role == "name-table" || role == "equipment-table" || role == "item-table" || role == "gameplay-record") continue;
                string file = DqixSemanticEntity.FileNameOf(resource.RelativePath);
                if (file.Length > 0) text.Append(file).Append('\n');
            }
            foreach (DqixSemanticRelationship relationship in entity.Relationships)
            {
                if (!String.IsNullOrEmpty(relationship.TargetEntityId)) text.Append(relationship.TargetEntityId).Append('\n');
                if (!String.IsNullOrEmpty(relationship.TargetResourceId)) text.Append(relationship.TargetResourceId).Append('\n');
            }
            entity.SearchTextCache = text.ToString();
            return entity.SearchTextCache;
        }

        /// <summary>Search text for a resource row: every linked monster's names, ids, model code and filenames.</summary>
        public string SearchTextForResource(string resourceId)
        {
            if (String.IsNullOrEmpty(resourceId)) return "";
            if (resourceSearchText == null)
            {
                Dictionary<string, string> built = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, List<DqixSemanticEntity>> pair in byResource)
                {
                    StringBuilder text = new StringBuilder();
                    foreach (DqixSemanticEntity entity in pair.Value)
                    {
                        bool naming = false;
                        foreach (DqixSemanticResource resource in entity.Resources)
                            if (String.Equals(resource.ResourceId, pair.Key, StringComparison.Ordinal) && IsSearchRole(resource.Role)) { naming = true; break; }
                        if (!naming) continue;
                        text.Append(EntitySearchText(entity)).Append('\n');
                    }
                    if (text.Length > 0) built[pair.Key] = text.ToString();
                }
                resourceSearchText = built;
            }
            string value;
            return resourceSearchText.TryGetValue(resourceId, out value) ? value : "";
        }

        /// <summary>Ordered related resources for one monster: model, package, textures, animations, gameplay record.</summary>
        public IList<DqixMonsterRelatedItem> RelatedItems(DqixSemanticEntity entity, string language)
        {
            List<DqixMonsterRelatedItem> items = new List<DqixMonsterRelatedItem>();
            if (entity == null) return items;
            HashSet<string> textureKeys = new HashSet<string>(StringComparer.Ordinal);
            DqixSemanticResource model = entity.FindResourceByRole("model");
            if (model != null)
                items.Add(new DqixMonsterRelatedItem { Kind = "model", ResourceId = model.ResourceId, Label = "Model: " + DqixSemanticEntity.FileNameOf(model.RelativePath) + " (" + model.ResourceId + ")", Confidence = model.Confidence, Detail = model.RelativePath });
            DqixSemanticResource package = entity.FindResourceByRole("model-package");
            if (package != null)
                items.Add(new DqixMonsterRelatedItem { Kind = "package", ResourceId = package.ResourceId, Label = "Model package: " + DqixSemanticEntity.FileNameOf(package.RelativePath) + " (" + package.ResourceId + ")", Confidence = package.Confidence, Detail = package.RelativePath });
            foreach (DqixSemanticResource resource in entity.Resources)
            {
                if (!String.Equals(resource.Role, "embedded-texture", StringComparison.OrdinalIgnoreCase)) continue;
                string key = resource.ResourceId + "|" + resource.EvidenceRecord;
                if (!textureKeys.Add(key)) continue;
                string note = resource.EvidenceRecord;
                items.Add(new DqixMonsterRelatedItem { Kind = "texture", ResourceId = resource.ResourceId, Label = "Embedded texture [verified]: " + (note.Length == 0 ? resource.ResourceId : note) + " in " + (model == null ? "" : DqixSemanticEntity.FileNameOf(model.RelativePath)), Confidence = resource.Confidence, Detail = resource.EvidenceNote });
            }
            foreach (DqixSemanticRelationship relationship in entity.Relationships)
            {
                if (!String.Equals(relationship.Type, "animation", StringComparison.OrdinalIgnoreCase)) continue;
                DqixSemanticResource resource = entity.FindResourceById(relationship.TargetResourceId);
                string file = resource == null ? relationship.TargetResourceId : DqixSemanticEntity.FileNameOf(resource.RelativePath);
                string kind = resource == null ? "" : " (" + resource.Role + ")";
                items.Add(new DqixMonsterRelatedItem { Kind = "animation", ResourceId = relationship.TargetResourceId, Label = "Animation [" + relationship.Confidence + "]: " + file + kind + " (" + relationship.TargetResourceId + ")", Confidence = relationship.Confidence, Detail = relationship.EvidenceNote });
            }
            foreach (DqixSemanticRelationship relationship in entity.Relationships)
            {
                if (!String.Equals(relationship.Type, "gameplay-record", StringComparison.OrdinalIgnoreCase)) continue;
                DqixSemanticResource resource = entity.FindResourceById(relationship.TargetResourceId);
                string file = resource == null ? relationship.TargetResourceId : DqixSemanticEntity.FileNameOf(resource.RelativePath);
                items.Add(new DqixMonsterRelatedItem { Kind = "gameplay-record", ResourceId = relationship.TargetResourceId, Label = "Gameplay record [verified]: " + file + " (" + relationship.TargetResourceId + ")", Confidence = relationship.Confidence, Detail = relationship.EvidenceRecord });
            }
            return items;
        }

        /// <summary>
        /// Related resources for an equipment or item entity: field and menu models, embedded and
        /// external textures, icon, shared visual assets, gameplay record and the equipment entity link.
        /// Monsters keep using RelatedItems above.
        /// </summary>
        public IList<DqixMonsterRelatedItem> RelatedItemsForEntity(DqixSemanticEntity entity, string language)
        {
            if (entity == null) return new List<DqixMonsterRelatedItem>();
            if (String.Equals(entity.EntityType, "monster", StringComparison.OrdinalIgnoreCase)) return RelatedItems(entity, language);
            List<DqixMonsterRelatedItem> items = new List<DqixMonsterRelatedItem>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (DqixSemanticResource resource in entity.Resources)
            {
                if (!String.Equals(resource.Role, "model", StringComparison.OrdinalIgnoreCase)) continue;
                string variant = resource.EvidenceRecord.IndexOf("variant=menu", StringComparison.OrdinalIgnoreCase) >= 0 ? "menu"
                    : resource.EvidenceRecord.IndexOf("variant=field", StringComparison.OrdinalIgnoreCase) >= 0 ? "field" : "model";
                if (!seen.Add("model|" + resource.ResourceId + "|" + variant)) continue;
                items.Add(new DqixMonsterRelatedItem { Kind = "model", ResourceId = resource.ResourceId, Label = "Model (" + variant + ") [" + resource.Confidence + "]: " + DqixSemanticEntity.FileNameOf(resource.RelativePath) + " (" + resource.ResourceId + ")", Confidence = resource.Confidence, Detail = resource.RelativePath });
            }
            foreach (DqixSemanticResource resource in entity.Resources)
            {
                if (!String.Equals(resource.Role, "icon", StringComparison.OrdinalIgnoreCase)) continue;
                if (!seen.Add("icon|" + resource.ResourceId)) continue;
                items.Add(new DqixMonsterRelatedItem { Kind = "icon", ResourceId = resource.ResourceId, Label = "Item icon [" + resource.Confidence + "]: " + DqixSemanticEntity.FileNameOf(resource.RelativePath) + " (" + resource.ResourceId + ")", Confidence = resource.Confidence, Detail = resource.RelativePath });
            }
            foreach (DqixSemanticResource resource in entity.Resources)
            {
                bool embedded = String.Equals(resource.Role, "embedded-texture", StringComparison.OrdinalIgnoreCase);
                bool external = String.Equals(resource.Role, "external-texture", StringComparison.OrdinalIgnoreCase) || String.Equals(resource.Role, "texture", StringComparison.OrdinalIgnoreCase);
                if (!embedded && !external) continue;
                if (!seen.Add("texture|" + resource.ResourceId + "|" + (embedded ? resource.EvidenceRecord : ""))) continue;
                string label = embedded
                    ? "Embedded texture [" + resource.Confidence + "]: " + resource.EvidenceRecord + " (in " + resource.ResourceId + ")"
                    : "Texture [" + resource.Confidence + "]: " + DqixSemanticEntity.FileNameOf(resource.RelativePath) + " (" + resource.ResourceId + ")";
                items.Add(new DqixMonsterRelatedItem { Kind = "texture", ResourceId = resource.ResourceId, Label = label, Confidence = resource.Confidence, Detail = resource.EvidenceNote });
            }
            foreach (DqixSemanticRelationship relationship in entity.Relationships)
            {
                string type = relationship.Type ?? "";
                if (String.Equals(type, "equipment", StringComparison.OrdinalIgnoreCase) && relationship.TargetEntityId.Length > 0)
                {
                    if (seen.Add("entity|" + relationship.TargetEntityId))
                        items.Add(new DqixMonsterRelatedItem { Kind = "entity", TargetEntityId = relationship.TargetEntityId, Label = "Equipment entity [" + relationship.Confidence + "]: " + relationship.TargetEntityId, Confidence = relationship.Confidence, Detail = relationship.EvidenceNote });
                    continue;
                }
                if (String.Equals(type, "gameplay-record", StringComparison.OrdinalIgnoreCase) && relationship.TargetResourceId.Length > 0)
                {
                    if (seen.Add("gameplay-record|" + relationship.TargetResourceId))
                    {
                        DqixSemanticResource r = entity.FindResourceById(relationship.TargetResourceId);
                        string file = r == null ? relationship.TargetResourceId : DqixSemanticEntity.FileNameOf(r.RelativePath);
                        items.Add(new DqixMonsterRelatedItem { Kind = "gameplay-record", ResourceId = relationship.TargetResourceId, Label = "Gameplay record [" + relationship.Confidence + "]: " + file + " (" + relationship.TargetResourceId + ")", Confidence = relationship.Confidence, Detail = relationship.EvidenceRecord });
                    }
                    continue;
                }
                if (String.Equals(type, "other", StringComparison.OrdinalIgnoreCase) && relationship.TargetResourceId.Length > 0)
                {
                    if (seen.Add("shared|" + relationship.TargetResourceId + "|" + relationship.Confidence))
                    {
                        DqixSemanticResource r = entity.FindResourceById(relationship.TargetResourceId);
                        string file = r == null ? relationship.TargetResourceId : DqixSemanticEntity.FileNameOf(r.RelativePath);
                        items.Add(new DqixMonsterRelatedItem { Kind = "shared-visual-asset", ResourceId = relationship.TargetResourceId, Label = "Shared visual asset [ambiguous]: " + file + " (" + relationship.TargetResourceId + ")", Confidence = relationship.Confidence, Detail = relationship.EvidenceNote });
                    }
                    continue;
                }
                if ((String.Equals(type, "model", StringComparison.OrdinalIgnoreCase) || String.Equals(type, "texture", StringComparison.OrdinalIgnoreCase) || String.Equals(type, "icon", StringComparison.OrdinalIgnoreCase)) && relationship.TargetResourceId.Length > 0)
                {
                    if (entity.FindResourceById(relationship.TargetResourceId) != null) continue;
                    if (seen.Add(type + "|" + relationship.TargetResourceId))
                        items.Add(new DqixMonsterRelatedItem { Kind = type, ResourceId = relationship.TargetResourceId, Label = type + " [" + relationship.Confidence + "]: " + relationship.TargetResourceId, Confidence = relationship.Confidence, Detail = relationship.EvidenceNote });
                }
            }
            return items;
        }
    }

    /// <summary>
    /// Pure filter and sort model for the monster catalogue. It reads only index metadata, so
    /// interaction never decodes an asset. The whole filtered set is sorted before paging.
    /// </summary>
    public sealed class DqixMonsterBrowserModel
    {
        public DqixSemanticIndex Index;
        public string Language = "en";
        public string SearchText = "";
        public string FilterField = "";
        public string FilterExpression = "";
        public string SortField = "MonsterNumber";
        public bool SortDescending;
        public string FilterError = "";

        public static readonly string[] SortFields = new string[]
        {
            "Name", "BestiaryNumber", "MonsterNumber", "ModelCode", "Family", "Level", "Hp", "Attack", "Defense",
            "GeometryComplexity", "TextureCount", "AnimationCount", "VariantCount"
        };

        public static readonly string[] FilterFields = new string[]
        {
            "Family", "Level", "Hp", "Attack", "Defense", "GeometryComplexity", "TextureCount", "AnimationCount",
            "VariantCount", "BestiaryNumber", "MonsterNumber"
        };

        public DqixMonsterBrowserModel() { }
        public DqixMonsterBrowserModel(DqixSemanticIndex index) { Index = index; }

        public static string FieldLabel(string field)
        {
            switch (field)
            {
                case "Name": return "Name";
                case "BestiaryNumber": return "Bestiary number";
                case "MonsterNumber": return "Internal monster number";
                case "ModelCode": return "Model code";
                case "Family": return "Family id";
                case "Level": return "Level";
                case "Hp": return "HP";
                case "Attack": return "Attack";
                case "Defense": return "Defense";
                case "GeometryComplexity": return "Geometry complexity";
                case "TextureCount": return "Texture count";
                case "AnimationCount": return "Animation count";
                case "VariantCount": return "Variant count";
            }
            return field ?? "";
        }

        public static string SortOptionLabel(string field, bool descending)
        {
            return FieldLabel(field) + (descending ? " (descending)" : " (ascending)");
        }

        public static bool ParseSortOption(string option, out string field, out bool descending)
        {
            field = "MonsterNumber"; descending = false;
            if (String.IsNullOrEmpty(option)) return false;
            string text = option.Trim();
            if (text.EndsWith(" (descending)", StringComparison.Ordinal)) { descending = true; text = text.Substring(0, text.Length - " (descending)".Length); }
            else if (text.EndsWith(" (ascending)", StringComparison.Ordinal)) { text = text.Substring(0, text.Length - " (ascending)".Length); }
            foreach (string known in SortFields)
                if (String.Equals(FieldLabel(known), text, StringComparison.OrdinalIgnoreCase)) { field = known; return true; }
            return false;
        }

        public static int? FieldValue(DqixSemanticEntity entity, string field)
        {
            if (entity == null) return null;
            switch (field)
            {
                case "BestiaryNumber": return entity.BestiaryNumber;
                case "MonsterNumber": return entity.MonsterNumber;
                case "Family": return entity.Family;
                case "Level": return entity.Level;
                case "Hp": return entity.Hp;
                case "Attack": return entity.Attack;
                case "Defense": return entity.Defense;
                case "GeometryComplexity": return entity.GeometryComplexity;
                case "TextureCount": return entity.TextureCount;
                case "AnimationCount": return entity.AnimationCount;
                case "VariantCount": return entity.VariantCount;
            }
            return null;
        }

        // Filter expression: N, a..b, >=N, <=N, >N, <N, =N. Blank means no filter.
        public static bool TryParseFilter(string expression, out string op, out int[] values, out string error)
        {
            op = ""; values = null; error = "";
            string text = (expression ?? "").Trim();
            if (text.Length == 0) { op = "none"; return true; }
            foreach (string candidate in new string[] { ">=", "<=", ">", "<", "=" })
            {
                if (text.StartsWith(candidate, StringComparison.Ordinal))
                {
                    int value;
                    if (!Int32.TryParse(text.Substring(candidate.Length).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    {
                        error = "Enter a whole number after " + candidate + ".";
                        return false;
                    }
                    op = candidate; values = new int[] { value }; return true;
                }
            }
            int split = text.IndexOf("..", StringComparison.Ordinal);
            if (split >= 0)
            {
                int low, high;
                if (!Int32.TryParse(text.Substring(0, split).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out low) ||
                    !Int32.TryParse(text.Substring(split + 2).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out high) || high < low)
                {
                    error = "Enter a range as low..high with low <= high.";
                    return false;
                }
                op = "range"; values = new int[] { low, high }; return true;
            }
            int exact;
            if (!Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out exact))
            {
                error = "Enter a whole number, a range low..high, or >=N, <=N, >N, <N or =N.";
                return false;
            }
            op = "="; values = new int[] { exact }; return true;
        }

        static bool MatchesFilter(int? value, string op, int[] values)
        {
            if (op == "none") return true;
            if (!value.HasValue) return false; // unknown metadata never matches a numeric filter
            int v = value.Value;
            switch (op)
            {
                case ">=": return v >= values[0];
                case "<=": return v <= values[0];
                case ">": return v > values[0];
                case "<": return v < values[0];
                case "=": return v == values[0];
                case "range": return v >= values[0] && v <= values[1];
            }
            return true;
        }

        public List<DqixSemanticEntity> Evaluate()
        {
            FilterError = "";
            List<DqixSemanticEntity> result = new List<DqixSemanticEntity>();
            if (Index == null || !Index.IsLoaded) return result;
            string filterOp = "none"; int[] filterValues = null;
            bool hasFilterField = !String.IsNullOrEmpty(FilterField);
            if (hasFilterField)
            {
                if (!TryParseFilter(FilterExpression, out filterOp, out filterValues, out FilterError)) return result;
                bool knownField = false;
                foreach (string field in FilterFields) if (String.Equals(field, FilterField, StringComparison.Ordinal)) { knownField = true; break; }
                if (!knownField) { FilterError = "Unknown filter field: " + FilterField; return result; }
            }
            string[] tokens = (SearchText ?? "").Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (DqixSemanticEntity entity in Index.Entities)
            {
                if (!String.Equals(entity.EntityType, "monster", StringComparison.OrdinalIgnoreCase)) continue;
                if (hasFilterField && !MatchesFilter(FieldValue(entity, FilterField), filterOp, filterValues)) continue;
                if (tokens.Length > 0)
                {
                    string haystack = Index.EntitySearchText(entity);
                    bool all = true;
                    foreach (string token in tokens)
                        if (haystack.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) { all = false; break; }
                    if (!all) continue;
                }
                result.Add(entity);
            }
            string mode = String.IsNullOrEmpty(SortField) ? "MonsterNumber" : SortField;
            result.Sort(delegate(DqixSemanticEntity a, DqixSemanticEntity b) { return Compare(a, b, mode, SortDescending); });
            return result;
        }

        int Compare(DqixSemanticEntity a, DqixSemanticEntity b, string field, bool descending)
        {
            int order;
            if (field == "Name")
            {
                string left = Index.EntityLabel(a, Language, DqixSemanticNameMode.InGame);
                string right = Index.EntityLabel(b, Language, DqixSemanticNameMode.InGame);
                order = CompareText(left, right, descending);
            }
            else if (field == "ModelCode")
            {
                order = CompareText(a.ModelCode, b.ModelCode, descending);
            }
            else
            {
                order = CompareNumber(FieldValue(a, field), FieldValue(b, field), descending);
            }
            if (order != 0) return order;
            // Stable secondary order: internal number ascending, then entity id ordinal.
            order = CompareNumber(a.MonsterNumber, b.MonsterNumber, false);
            if (order != 0) return order;
            return String.CompareOrdinal(a.EntityId, b.EntityId);
        }

        // Missing (null or empty) values always sort last, ascending or descending.
        static int CompareText(string left, string right, bool descending)
        {
            bool leftMissing = String.IsNullOrEmpty(left), rightMissing = String.IsNullOrEmpty(right);
            if (leftMissing && rightMissing) return 0;
            if (leftMissing) return 1;
            if (rightMissing) return -1;
            int order = StringComparer.OrdinalIgnoreCase.Compare(left, right);
            return descending ? -order : order;
        }

        static int CompareNumber(int? left, int? right, bool descending)
        {
            if (!left.HasValue && !right.HasValue) return 0;
            if (!left.HasValue) return 1;
            if (!right.HasValue) return -1;
            int order = left.Value.CompareTo(right.Value);
            return descending ? -order : order;
        }
    }

    /// <summary>
    /// Pure filter and sort model for the equipment and item catalogue. It reads only index fields
    /// that the v1.1 index carries (Name, Category, WeaponType, ItemId, ModelAvailability and
    /// ModelGroup). Attack, Defence, Price and vocation fields are not exposed. Interaction never
    /// decodes an asset. The whole filtered set is sorted before paging.
    /// </summary>
    public sealed class DqixEquipmentItemBrowserModel
    {
        public DqixSemanticIndex Index;
        public string Language = "en";
        public string SearchText = "";
        public string EntityTypeFilter = ""; // "" all, "equipment" or "item"
        public string FilterField = "";
        public string FilterExpression = "";
        public string SortField = "Name";
        public bool SortDescending;
        public string FilterError = "";

        // Candidate field order. The offered lists are computed per index from its own confidence and
        // availability (AvailableSortFields / AvailableFilterFields); an absent or unverified field is
        // not offered and cannot drive a sort or filter.
        public static readonly string[] CandidateSortFields = new string[] { "Name", "Category", "WeaponType", "ItemId", "ModelAvailability", "ModelGroup" };
        public static readonly string[] CandidateFilterFields = new string[] { "ItemId", "Category", "WeaponType", "ModelAvailability", "ModelGroup" };
        public static readonly string[] TypeFilters = new string[] { "", "equipment", "item" };

        public DqixEquipmentItemBrowserModel() { }
        public DqixEquipmentItemBrowserModel(DqixSemanticIndex index) { Index = index; }

        /// <summary>True when a confidence label is verified or legacy (absent confidence in an older index).</summary>
        public static bool IsVerifiedConfidence(string confidence)
        {
            return String.IsNullOrEmpty(confidence) || String.Equals(confidence, "verified", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Sort fields this index supports. Missing fields and fields with unverified values are omitted.</summary>
        public static string[] AvailableSortFields(DqixSemanticIndex index)
        {
            List<string> fields = new List<string>();
            foreach (string field in CandidateSortFields) if (FieldSupported(index, field)) fields.Add(field);
            return fields.ToArray();
        }

        /// <summary>Filter fields this index supports (sort fields without Name, in filter order).</summary>
        public static string[] AvailableFilterFields(DqixSemanticIndex index)
        {
            string[] sorts = AvailableSortFields(index);
            List<string> fields = new List<string>();
            foreach (string field in CandidateFilterFields) if (Array.IndexOf(sorts, field) >= 0) fields.Add(field);
            return fields.ToArray();
        }

        public IList<string> SortFields { get { return AvailableSortFields(Index); } }
        public IList<string> FilterFields { get { return AvailableFilterFields(Index); } }

        static bool FieldSupported(DqixSemanticIndex index, string field)
        {
            if (index == null || !index.IsLoaded) return false;
            bool present = false, verified = false, unverified = false;
            foreach (DqixSemanticEntity entity in index.Entities)
            {
                if (!entity.IsEquipment && !entity.IsItem) continue;
                switch (field)
                {
                    case "Name":
                        if (entity.HasVerifiedName || entity.TechnicalName.Length > 0) { present = true; verified = true; }
                        break;
                    case "Category":
                        if (entity.Category.Length > 0)
                        {
                            present = true;
                            if (IsVerifiedConfidence(entity.CategoryConfidence)) verified = true; else unverified = true;
                        }
                        break;
                    case "WeaponType":
                        if (entity.WeaponType.Length > 0)
                        {
                            present = true;
                            if (IsVerifiedConfidence(entity.WeaponTypeConfidence)) verified = true; else unverified = true;
                        }
                        break;
                    case "ItemId":
                        if (entity.ItemId.HasValue) { present = true; verified = true; }
                        break;
                    case "ModelAvailability":
                        if (entity.ModelAvailability.Length > 0) { present = true; verified = true; }
                        break;
                    case "ModelGroup":
                        if (entity.ModelCode.Length > 0) { present = true; verified = true; }
                        else if (entity.SharedModelGroup.Length > 0)
                        {
                            present = true;
                            if (IsVerifiedConfidence(entity.SharedModelGroupConfidence)) verified = true; else unverified = true;
                        }
                        break;
                }
            }
            return present && verified && !unverified;
        }

        public static string TypeLabel(string type)
        {
            if (type == "equipment") return "Equipment";
            if (type == "item") return "Items";
            return "All equipment and items";
        }

        public static string FieldLabel(string field)
        {
            switch (field)
            {
                case "Name": return "Name";
                case "Category": return "Category";
                case "WeaponType": return "Weapon type";
                case "ItemId": return "Item id";
                case "ModelAvailability": return "Model availability";
                case "ModelGroup": return "Model group";
            }
            return field ?? "";
        }

        public static string SortOptionLabel(string field, bool descending)
        {
            return FieldLabel(field) + (descending ? " (descending)" : " (ascending)");
        }

        /// <summary>Parses a sort option label against the fields this index offers.</summary>
        public bool TryParseSortOption(string option, out string field, out bool descending)
        {
            field = "Name"; descending = false;
            if (String.IsNullOrEmpty(option)) return false;
            string text = option.Trim();
            if (text.EndsWith(" (descending)", StringComparison.Ordinal)) { descending = true; text = text.Substring(0, text.Length - " (descending)".Length); }
            else if (text.EndsWith(" (ascending)", StringComparison.Ordinal)) { text = text.Substring(0, text.Length - " (ascending)".Length); }
            foreach (string known in SortFields)
                if (String.Equals(FieldLabel(known), text, StringComparison.OrdinalIgnoreCase)) { field = known; return true; }
            return false;
        }

        /// <summary>Legacy parse over every candidate field; pages and tests should use TryParseSortOption.</summary>
        public static bool ParseSortOption(string option, out string field, out bool descending)
        {
            field = "Name"; descending = false;
            if (String.IsNullOrEmpty(option)) return false;
            string text = option.Trim();
            if (text.EndsWith(" (descending)", StringComparison.Ordinal)) { descending = true; text = text.Substring(0, text.Length - " (descending)".Length); }
            else if (text.EndsWith(" (ascending)", StringComparison.Ordinal)) { text = text.Substring(0, text.Length - " (ascending)".Length); }
            foreach (string known in CandidateSortFields)
                if (String.Equals(FieldLabel(known), text, StringComparison.OrdinalIgnoreCase)) { field = known; return true; }
            return false;
        }

        public static string FieldValue(DqixSemanticEntity entity, string field)
        {
            if (entity == null) return "";
            switch (field)
            {
                case "Category": return entity.Category ?? "";
                case "WeaponType": return entity.WeaponType ?? "";
                case "ModelAvailability": return entity.ModelAvailability ?? "";
                case "ModelGroup": return entity.ModelGroupValue ?? "";
            }
            return "";
        }

        public List<DqixSemanticEntity> Evaluate()
        {
            FilterError = "";
            List<DqixSemanticEntity> result = new List<DqixSemanticEntity>();
            if (Index == null || !Index.IsLoaded) return result;
            string filterOp = "none"; int[] filterValues = null;
            bool hasFilterField = !String.IsNullOrEmpty(FilterField);
            bool knownField = false;
            if (hasFilterField)
            {
                foreach (string field in FilterFields) if (String.Equals(field, FilterField, StringComparison.Ordinal)) { knownField = true; break; }
                if (!knownField) { FilterError = "Filter field is not available in this index: " + FilterField; return result; }
                if (FilterField == "ItemId")
                {
                    if (!DqixMonsterBrowserModel.TryParseFilter(FilterExpression, out filterOp, out filterValues, out FilterError)) return result;
                }
            }
            string typeWanted = EntityTypeFilter ?? "";
            if (typeWanted.Length > 0 && typeWanted != "equipment" && typeWanted != "item") { FilterError = "Unknown entity type filter: " + typeWanted; return result; }
            string textValue = (FilterExpression ?? "").Trim();
            string[] tokens = (SearchText ?? "").Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (DqixSemanticEntity entity in Index.Entities)
            {
                if (!entity.IsEquipment && !entity.IsItem) continue;
                if (typeWanted.Length > 0 && !String.Equals(entity.EntityType, typeWanted, StringComparison.OrdinalIgnoreCase)) continue;
                if (hasFilterField)
                {
                    if (FilterField == "ItemId")
                    {
                        if (!MatchesNumber(entity.ItemId, filterOp, filterValues)) continue;
                    }
                    else if (textValue.Length > 0)
                    {
                        string value = FieldValue(entity, FilterField);
                        if (value.IndexOf(textValue, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    }
                }
                if (tokens.Length > 0)
                {
                    string haystack = Index.EntitySearchText(entity);
                    bool all = true;
                    foreach (string token in tokens)
                        if (haystack.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) { all = false; break; }
                    if (!all) continue;
                }
                result.Add(entity);
            }
            string mode = String.IsNullOrEmpty(SortField) ? "Name" : SortField;
            // An unavailable or unverified sort field falls back to Name; inferred values never sort.
            bool modeOffered = false;
            foreach (string field in SortFields) if (String.Equals(field, mode, StringComparison.Ordinal)) { modeOffered = true; break; }
            if (!modeOffered) mode = "Name";
            result.Sort(delegate(DqixSemanticEntity a, DqixSemanticEntity b) { return Compare(a, b, mode, SortDescending); });
            return result;
        }

        static bool MatchesNumber(int? value, string op, int[] values)
        {
            if (op == "none") return true;
            if (!value.HasValue) return false;
            int v = value.Value;
            switch (op)
            {
                case ">=": return v >= values[0];
                case "<=": return v <= values[0];
                case ">": return v > values[0];
                case "<": return v < values[0];
                case "=": return v == values[0];
                case "range": return v >= values[0] && v <= values[1];
            }
            return true;
        }

        int Compare(DqixSemanticEntity a, DqixSemanticEntity b, string field, bool descending)
        {
            int order;
            if (field == "Name")
            {
                // Friendly verified name first; where none exists the technical filename stays.
                string left = Index.EntityLabel(a, Language, DqixSemanticNameMode.InGame);
                string right = Index.EntityLabel(b, Language, DqixSemanticNameMode.InGame);
                order = NaturalCompare(left, right, descending);
            }
            else if (field == "ItemId")
            {
                order = CompareNumber(a.ItemId, b.ItemId, descending);
            }
            else
            {
                order = CompareText(FieldValue(a, field), FieldValue(b, field), descending);
            }
            if (order != 0) return order;
            // Stable secondary order: item id ascending, then entity id ordinal.
            order = CompareNumber(a.ItemId, b.ItemId, false);
            if (order != 0) return order;
            return String.CompareOrdinal(a.EntityId, b.EntityId);
        }

        // Natural order: digit runs compare as numbers, text compares case-insensitively.
        public static int NaturalCompare(string left, string right, bool descending)
        {
            if (String.IsNullOrEmpty(left) && String.IsNullOrEmpty(right)) return 0;
            if (String.IsNullOrEmpty(left)) return 1;
            if (String.IsNullOrEmpty(right)) return -1;
            int i = 0, j = 0, order = 0;
            while (i < left.Length && j < right.Length && order == 0)
            {
                bool digitLeft = left[i] >= '0' && left[i] <= '9';
                bool digitRight = right[j] >= '0' && right[j] <= '9';
                if (digitLeft && digitRight)
                {
                    int endLeft = i; while (endLeft < left.Length && left[endLeft] >= '0' && left[endLeft] <= '9') endLeft++;
                    int endRight = j; while (endRight < right.Length && right[endRight] >= '0' && right[endRight] <= '9') endRight++;
                    int numberLeft = i, numberRight = j;
                    while (numberLeft + 1 < endLeft && left[numberLeft] == '0') numberLeft++;
                    while (numberRight + 1 < endRight && right[numberRight] == '0') numberRight++;
                    int lengthLeft = endLeft - numberLeft, lengthRight = endRight - numberRight;
                    if (lengthLeft != lengthRight) order = lengthLeft < lengthRight ? -1 : 1;
                    else order = String.CompareOrdinal(left, numberLeft, right, numberRight, lengthLeft);
                    if (order == 0) order = (endLeft - i).CompareTo(endRight - j);
                    i = endLeft; j = endRight;
                }
                else
                {
                    char cLeft = Char.ToUpperInvariant(left[i]), cRight = Char.ToUpperInvariant(right[j]);
                    if (cLeft != cRight) order = cLeft < cRight ? -1 : 1;
                    i++; j++;
                }
            }
            if (order == 0) order = (left.Length - i).CompareTo(right.Length - j);
            return descending ? -order : order;
        }

        static int CompareText(string left, string right, bool descending)
        {
            bool leftMissing = String.IsNullOrEmpty(left), rightMissing = String.IsNullOrEmpty(right);
            if (leftMissing && rightMissing) return 0;
            if (leftMissing) return 1;
            if (rightMissing) return -1;
            int order = StringComparer.OrdinalIgnoreCase.Compare(left, right);
            return descending ? -order : order;
        }

        static int CompareNumber(int? left, int? right, bool descending)
        {
            if (!left.HasValue && !right.HasValue) return 0;
            if (!left.HasValue) return 1;
            if (!right.HasValue) return -1;
            int order = left.Value.CompareTo(right.Value);
            return descending ? -order : order;
        }
    }
}
