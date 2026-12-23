// Prepared database schema versions, compatibility checks, migrations and recovery.
//
// Application version and database schema version are deliberately separate. A GUI, movie,
// navigation or other application-only update changes ApplicationVersion but leaves the schema
// version and every data/stage key unchanged. A prepared database records its own schema version
// in <build>/prepared-database.json. Databases prepared before this manifest existed are schema 1
// (legacy); they remain readable without an implicit rewrite. Migration to schema 2 adds the
// manifest and makes the pointer portable (relative paths), using a journal and backup so an
// interrupted migration restores the previous bytes instead of leaving a partial database.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixDatabaseCompatibility
{
    public int SchemaVersion;
    public int MinimumReaderVersion;
    public int SupportedSchemaVersion;
    public string State;
    public bool Usable;
    public string Reason;
    public string ManifestPath;
    public string Build;
    public string RomSHA256;
    public string DataFingerprint;
    public string ApplicationVersion;
    public int MigratedFrom;
}

public sealed class DqixDatabaseMigrationResult
{
    public string Action;
    public int FromSchema;
    public int ToSchema;
    public string State;
    public string Reason;
    public string ManifestPath;
    public string PointerPath;
    public int PointerSchema;
    public bool Recovered;
}

public static class DqixDatabaseSchema
{
    public const string Kind = "dqix-prepared-database";
    public const string FileName = "prepared-database.json";
    public const string PointerName = "prepared-workspace.json";
    public const string PointerKind = "dqix-prepared-workspace";
    public const string MigrationJournalName = "database-migration-journal.json";
    public const string MigrationJournalKind = "dqix-database-migration";
    public const int LegacySchemaVersion = 1;
    public const int CurrentSchemaVersion = 2;

    public static int CurrentApplicationSchemaVersion { get { return CurrentSchemaVersion; } }
    public static int MinimumSupportedSchemaVersion { get { return LegacySchemaVersion; } }

    public static string CurrentApplicationVersion()
    {
        try
        {
            System.Reflection.Assembly assembly = typeof(DqixDatabaseSchema).Assembly;
            object[] attributes = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
            if (attributes != null && attributes.Length > 0)
            {
                string value = ((System.Reflection.AssemblyInformationalVersionAttribute)attributes[0]).InformationalVersion;
                if (!String.IsNullOrWhiteSpace(value)) return value.Trim();
            }
            System.Reflection.AssemblyName name = assembly.GetName();
            if (name != null && name.Version != null) return name.Version.ToString();
        }
        catch (Exception) { }
        return "unknown";
    }

    public static DqixDatabaseCompatibility Check(string buildDirectory)
    {
        return Check(buildDirectory, null);
    }

    public static DqixDatabaseCompatibility Check(string buildDirectory, string expectedRomSHA256)
    {
        DqixDatabaseCompatibility result = new DqixDatabaseCompatibility();
        result.SupportedSchemaVersion = CurrentSchemaVersion;
        result.State = "legacy";
        result.SchemaVersion = LegacySchemaVersion;
        result.MinimumReaderVersion = 1;
        result.Usable = true;
        result.Reason = "No schema manifest is present; the database is read as legacy schema 1.";
        if (String.IsNullOrWhiteSpace(buildDirectory))
        {
            result.State = "damaged";
            result.Usable = false;
            result.Reason = "The prepared database folder is not known.";
            return result;
        }
        string build;
        try { build = Path.GetFullPath(buildDirectory); }
        catch (Exception error)
        {
            result.State = "damaged";
            result.Usable = false;
            result.Reason = "The prepared database path is not valid: " + error.Message;
            return result;
        }
        result.Build = Path.GetFileName(build.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string scope = Path.GetDirectoryName(build.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!String.IsNullOrEmpty(scope))
        {
            if (File.Exists(Path.Combine(scope, MigrationJournalName)))
            {
                result.State = "migration-interrupted";
                result.Usable = false;
                result.Reason = MigrationInterruptedReason(scope);
                return result;
            }
        }
        string manifest = Path.Combine(build, FileName);
        result.ManifestPath = manifest;
        if (!File.Exists(manifest))
        {
            result.State = "legacy";
            result.SchemaVersion = LegacySchemaVersion;
            result.Usable = true;
            result.Reason = "No schema manifest is present; the database is read as legacy schema 1.";
            return result;
        }
        Dictionary<string, object> data;
        try { data = ReadObject(manifest); }
        catch (Exception error)
        {
            result.State = "damaged";
            result.Usable = false;
            result.Reason = "The prepared database manifest cannot be read: " + error.Message;
            return result;
        }
        if (data == null)
        {
            result.State = "damaged";
            result.Usable = false;
            result.Reason = "The prepared database manifest is not a JSON object: " + manifest;
            return result;
        }
        string kind = GetString(data, "Kind");
        if (!String.Equals(kind, Kind, StringComparison.Ordinal))
        {
            result.State = "incompatible";
            result.Usable = false;
            result.Reason = "The prepared database manifest has an unknown Kind '" + kind + "'; expected '" + Kind + "'.";
            return result;
        }
        int schema;
        if (!TryGetInt(data, "SchemaVersion", out schema))
        {
            result.State = "damaged";
            result.Usable = false;
            result.Reason = "The prepared database manifest does not record a numeric SchemaVersion.";
            return result;
        }
        int minimumReader;
        if (!TryGetInt(data, "MinimumReaderVersion", out minimumReader) || minimumReader < 1) minimumReader = schema;
        result.SchemaVersion = schema;
        result.MinimumReaderVersion = minimumReader;
        result.RomSHA256 = GetString(data, "RomSHA256");
        result.DataFingerprint = GetString(data, "DataFingerprint");
        result.ApplicationVersion = GetString(data, "ApplicationVersion");
        int migratedFrom;
        if (TryGetInt(data, "MigratedFrom", out migratedFrom)) result.MigratedFrom = migratedFrom;

        if (schema > CurrentSchemaVersion)
        {
            result.State = "incompatible";
            result.Usable = false;
            result.Reason = "Prepared database schema version " + schema.ToString(CultureInfo.InvariantCulture) +
                " is newer than this application supports (" + CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture) +
                "). Update the application; this database was not changed.";
            return result;
        }
        if (schema < MinimumSupportedSchemaVersion)
        {
            result.State = "incompatible";
            result.Usable = false;
            result.Reason = "Prepared database schema version " + schema.ToString(CultureInfo.InvariantCulture) +
                " is older than the minimum supported version " + MinimumSupportedSchemaVersion.ToString(CultureInfo.InvariantCulture) + ".";
            return result;
        }
        if (minimumReader > CurrentSchemaVersion)
        {
            result.State = "incompatible";
            result.Usable = false;
            result.Reason = "Prepared database schema version " + schema.ToString(CultureInfo.InvariantCulture) +
                " needs a reader that supports schema " + minimumReader.ToString(CultureInfo.InvariantCulture) +
                "; this application supports up to schema " + CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture) + ".";
            return result;
        }
        if (!String.IsNullOrWhiteSpace(expectedRomSHA256) && !String.IsNullOrWhiteSpace(result.RomSHA256) &&
            !String.Equals(result.RomSHA256, expectedRomSHA256, StringComparison.OrdinalIgnoreCase))
        {
            result.State = "incompatible";
            result.Usable = false;
            result.Reason = "The prepared database belongs to ROM " + result.RomSHA256 + ", not the expected ROM " + expectedRomSHA256 + ".";
            return result;
        }
        if (schema < CurrentSchemaVersion)
        {
            result.State = "migration-required";
            result.Usable = true;
            result.Reason = "Prepared database schema version " + schema.ToString(CultureInfo.InvariantCulture) +
                " is readable and can be migrated to schema " + CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture) + ".";
            return result;
        }
        result.State = "current";
        result.Usable = true;
        result.Reason = "Prepared database schema version " + schema.ToString(CultureInfo.InvariantCulture) + " is current.";
        return result;
    }

    public static string WriteManifest(string buildDirectory, string romSHA256, string dataFingerprint, string buildName, string applicationVersion, int migratedFrom)
    {
        if (String.IsNullOrWhiteSpace(buildDirectory)) throw new ArgumentException("The prepared database folder is required.");
        string build = Path.GetFullPath(buildDirectory);
        if (!Directory.Exists(build)) throw new DirectoryNotFoundException("The prepared database folder is not there: " + build);
        string manifest = Path.Combine(build, FileName);
        if (File.Exists(manifest))
        {
            DqixDatabaseCompatibility existing = Check(build, romSHA256);
            if (!existing.Usable) throw new InvalidDataException(existing.Reason);
            if (existing.SchemaVersion > CurrentSchemaVersion)
                throw new InvalidDataException("Prepared database schema version " + existing.SchemaVersion + " is newer than this application supports.");
            if (existing.SchemaVersion == CurrentSchemaVersion && existing.MigratedFrom == 0 && migratedFrom == 0)
            {
                // A repeat activation of the same build keeps the existing compatibility record.
                if (String.IsNullOrWhiteSpace(existing.RomSHA256) || String.Equals(existing.RomSHA256, romSHA256 ?? "", StringComparison.OrdinalIgnoreCase)) return manifest;
            }
        }
        string appVersion = String.IsNullOrWhiteSpace(applicationVersion) ? CurrentApplicationVersion() : applicationVersion;
        Dictionary<string, object> data = new Dictionary<string, object>();
        data["Kind"] = Kind;
        data["SchemaVersion"] = CurrentSchemaVersion;
        data["DatabaseVersion"] = CurrentSchemaVersion;
        data["MinimumReaderVersion"] = 1;
        data["ApplicationVersion"] = appVersion ?? "unknown";
        data["RomSHA256"] = romSHA256 ?? "";
        data["DataFingerprint"] = dataFingerprint ?? "";
        data["Build"] = String.IsNullOrWhiteSpace(buildName) ? Path.GetFileName(build.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) : buildName;
        if (migratedFrom > 0) data["MigratedFrom"] = migratedFrom;
        data["CreatedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        WriteAtomic(manifest, Serialize(data));
        return manifest;
    }

    public static string MigrationInterruptedReason(string scopeDirectory)
    {
        string scope = Path.GetFullPath(scopeDirectory);
        return "A prepared database migration was interrupted in " + scope +
            ". Run the database migration recovery before opening this database: DQIXAssetExplorer.exe -MigrateDatabase -Recover -Workspace \"" +
            Path.GetDirectoryName(scope) + "\".";
    }

    public static DqixDatabaseMigrationResult Migrate(string scopeDirectory, string buildDirectory, string applicationVersion)
    {
        if (String.IsNullOrWhiteSpace(scopeDirectory) || String.IsNullOrWhiteSpace(buildDirectory))
            throw new ArgumentException("Both the prepared scope and build folders are required.");
        string scope = Path.GetFullPath(scopeDirectory);
        string build = Path.GetFullPath(buildDirectory);
        DqixDatabaseMigrationResult result = new DqixDatabaseMigrationResult();
        result.PointerPath = Path.Combine(scope, PointerName);
        result.ManifestPath = Path.Combine(build, FileName);
        result.FromSchema = LegacySchemaVersion;
        result.ToSchema = CurrentSchemaVersion;
        result.Action = "none";
        result.State = "current";

        DqixDatabaseMigrationResult recovered = Recover(scope, build);
        if (recovered != null && recovered.Recovered) result.Recovered = true;

        DqixDatabaseCompatibility before = Check(build);
        result.State = before.State;
        result.Reason = before.Reason;
        result.FromSchema = before.SchemaVersion;
        if (!before.Usable) throw new InvalidDataException(before.Reason);
        if (before.State == "current")
        {
            result.Action = "none";
            result.ToSchema = before.SchemaVersion;
            result.PointerSchema = PointerSchema(scope);
            return result;
        }
        if (!File.Exists(result.PointerPath))
            throw new InvalidDataException("No prepared-workspace pointer exists in " + scope + "; the database cannot be migrated safely.");
        Dictionary<string, object> pointer;
        try { pointer = ReadObject(result.PointerPath); }
        catch (Exception error) { throw new InvalidDataException("The prepared-workspace pointer cannot be read: " + error.Message); }
        if (pointer == null) throw new InvalidDataException("The prepared-workspace pointer is not a JSON object.");
        string pointerKind = GetString(pointer, "Kind");
        if (!String.Equals(pointerKind, PointerKind, StringComparison.Ordinal))
            throw new InvalidDataException("The prepared-workspace pointer has an unknown Kind '" + pointerKind + "'.");
        int pointerSchema;
        if (!TryGetInt(pointer, "SchemaVersion", out pointerSchema) || (pointerSchema != 1 && pointerSchema != 2))
            throw new InvalidDataException("The prepared-workspace pointer schema is not supported for migration.");

        string pointerData;
        string pointerCheckpoint;
        if (pointerSchema == 1)
        {
            pointerData = ResolvePointerPath(pointer, "DataWorkspace", null, scope);
            pointerCheckpoint = ResolvePointerPath(pointer, "Checkpoint", null, pointerData);
        }
        else
        {
            string dataRelative = GetString(pointer, "DataWorkspaceRelative");
            string checkpointRelative = GetString(pointer, "CheckpointRelative");
            pointerData = ResolvePointerPath(pointer, "DataWorkspaceRelative", dataRelative, scope);
            pointerCheckpoint = ResolvePointerPath(pointer, "CheckpointRelative", checkpointRelative, pointerData);
        }
        if (!String.Equals(TrimPath(pointerData), TrimPath(build), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The prepared-workspace pointer names a different database build (" + pointerData + "), not " + build + ".");
        if (!File.Exists(pointerCheckpoint))
            throw new InvalidDataException("The prepared workspace checkpoint is missing: " + pointerCheckpoint);
        string pointerRom = GetString(pointer, "RomSHA256");
        string expectedCheckpointHash = GetString(pointer, "CheckpointSHA256");
        if (String.IsNullOrWhiteSpace(expectedCheckpointHash))
            throw new InvalidDataException("The prepared-workspace pointer does not record CheckpointSHA256.");
        if (!String.Equals(HashFile(pointerCheckpoint), expectedCheckpointHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The prepared workspace checkpoint does not match its recorded CheckpointSHA256; the database was not changed.");
        if (!String.IsNullOrWhiteSpace(before.RomSHA256) && !String.IsNullOrWhiteSpace(pointerRom) &&
            !String.Equals(before.RomSHA256, pointerRom, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The pointer ROM identity does not match the prepared database manifest.");
        string rom = !String.IsNullOrWhiteSpace(pointerRom) ? pointerRom : before.RomSHA256;
        string fingerprint = GetString(pointer, "Fingerprint");
        if (String.IsNullOrWhiteSpace(fingerprint)) fingerprint = before.DataFingerprint;
        if (String.IsNullOrWhiteSpace(fingerprint)) fingerprint = ReadIdentityFingerprint(build);

        string id = Guid.NewGuid().ToString("N");
        string pointerBackup = result.PointerPath + ".database-backup-" + id;
        string manifestBackup = Path.Combine(scope, FileName + ".database-backup-" + id);
        bool pointerChanged = pointerSchema == 1;
        bool manifestExisted = File.Exists(result.ManifestPath);
        string journal = Path.Combine(scope, MigrationJournalName);
        try
        {
            if (pointerChanged) File.Copy(result.PointerPath, pointerBackup, false);
            if (manifestExisted) File.Copy(result.ManifestPath, manifestBackup, false);
            Dictionary<string, object> recovery = new Dictionary<string, object>();
            recovery["Kind"] = MigrationJournalKind;
            recovery["SchemaVersion"] = 1;
            recovery["TransactionId"] = id;
            recovery["TargetSchemaVersion"] = CurrentSchemaVersion;
            recovery["PointerName"] = PointerName;
            recovery["PointerChanged"] = pointerChanged;
            recovery["PointerBeforeSHA256"] = HashFile(result.PointerPath);
            recovery["PointerBackup"] = pointerChanged ? Path.GetFileName(pointerBackup) : "";
            recovery["ManifestName"] = FileName;
            recovery["ManifestExisted"] = manifestExisted;
            recovery["ManifestBackup"] = manifestExisted ? Path.GetFileName(manifestBackup) : "";
            recovery["ManifestBeforeSHA256"] = manifestExisted ? HashFile(result.ManifestPath) : "";
            recovery["Build"] = Path.GetFileName(build.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            recovery["StartedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            WriteAtomic(journal, Serialize(recovery));

            WriteManifest(build, rom, fingerprint, Path.GetFileName(build.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), applicationVersion, before.State == "legacy" ? LegacySchemaVersion : before.SchemaVersion);
            if (pointerChanged)
            {
                string dataRelative = RelativeInside(scope, build, "DataWorkspaceRelative");
                string checkpointRelative = RelativeInside(build, pointerCheckpoint, "CheckpointRelative");
                Dictionary<string, object> upgraded = new Dictionary<string, object>();
                upgraded["SchemaVersion"] = 2;
                upgraded["Kind"] = PointerKind;
                upgraded["RomSHA256"] = rom ?? "";
                if (!String.IsNullOrWhiteSpace(fingerprint)) upgraded["Fingerprint"] = fingerprint;
                string applicationFingerprint = GetString(pointer, "ApplicationFingerprint");
                if (!String.IsNullOrWhiteSpace(applicationFingerprint)) upgraded["ApplicationFingerprint"] = applicationFingerprint;
                upgraded["DataWorkspaceRelative"] = dataRelative;
                upgraded["CheckpointRelative"] = checkpointRelative;
                upgraded["CheckpointSHA256"] = expectedCheckpointHash;
                WriteAtomic(result.PointerPath, Serialize(upgraded));
            }
            DeleteIfExists(journal);
            DeleteIfExists(pointerBackup);
            DeleteIfExists(manifestBackup);
        }
        catch (Exception error)
        {
            try { RollBack(scope, build, journal); }
            catch (Exception rollbackError)
            {
                throw new InvalidDataException("The database migration failed (" + error.Message +
                    ") and recovery also failed (" + rollbackError.Message + "). Run -MigrateDatabase -Recover." );
            }
            throw new InvalidDataException("The database migration failed and the previous database was restored: " + error.Message, error);
        }

        DqixDatabaseCompatibility after = Check(build);
        result.Action = "migrated";
        result.State = after.State;
        result.Reason = after.Reason;
        result.ToSchema = after.SchemaVersion;
        result.PointerSchema = PointerSchema(scope);
        return result;
    }

    public static DqixDatabaseMigrationResult Recover(string scopeDirectory, string buildDirectory)
    {
        DqixDatabaseMigrationResult result = new DqixDatabaseMigrationResult();
        result.Action = "none";
        result.State = "unchanged";
        result.PointerPath = String.IsNullOrWhiteSpace(scopeDirectory) ? null : Path.Combine(Path.GetFullPath(scopeDirectory), PointerName);
        result.ManifestPath = String.IsNullOrWhiteSpace(buildDirectory) ? null : Path.Combine(Path.GetFullPath(buildDirectory), FileName);
        if (String.IsNullOrWhiteSpace(scopeDirectory)) return result;
        string scope = Path.GetFullPath(scopeDirectory);
        string journal = Path.Combine(scope, MigrationJournalName);
        if (!File.Exists(journal))
        {
            result.Reason = "No interrupted database migration was found.";
            return result;
        }
        string build = String.IsNullOrWhiteSpace(buildDirectory) ? null : Path.GetFullPath(buildDirectory);
        RollBack(scope, build, journal);
        result.Action = "recovered";
        result.Recovered = true;
        result.State = "restored";
        result.Reason = "The interrupted database migration was rolled back to its previous bytes.";
        return result;
    }

    public static string FindScopeWithPointer(string workspace)
    {
        if (String.IsNullOrWhiteSpace(workspace)) return null;
        string root = Path.GetFullPath(workspace);
        if (File.Exists(Path.Combine(root, PointerName))) return root;
        if (!Directory.Exists(root)) return null;
        List<string> candidates = new List<string>();
        foreach (string child in Directory.GetDirectories(root))
            if (File.Exists(Path.Combine(child, PointerName))) candidates.Add(child);
        string portable = Path.Combine(root, "DQIX_DATA");
        if (Directory.Exists(portable))
        {
            foreach (string rom in Directory.GetDirectories(portable))
                foreach (string scope in Directory.GetDirectories(rom))
                    if (File.Exists(Path.Combine(scope, PointerName))) candidates.Add(scope);
        }
        if (candidates.Count == 0) return null;
        if (candidates.Count > 1) throw new InvalidDataException("More than one prepared workspace pointer was found under " + root + "; name the scope folder that contains the database to migrate.");
        return candidates[0];
    }

    public static string FindBuildForScope(string scopeDirectory)
    {
        if (String.IsNullOrWhiteSpace(scopeDirectory)) return null;
        string pointerPath = Path.Combine(Path.GetFullPath(scopeDirectory), PointerName);
        if (!File.Exists(pointerPath)) return null;
        Dictionary<string, object> pointer = ReadObject(pointerPath);
        if (pointer == null) return null;
        string scope = Path.GetFullPath(scopeDirectory);
        int schema;
        TryGetInt(pointer, "SchemaVersion", out schema);
        if (schema == 2)
        {
            string relative = GetString(pointer, "DataWorkspaceRelative");
            return ResolvePointerPath(pointer, "DataWorkspaceRelative", relative, scope);
        }
        return ResolvePointerPath(pointer, "DataWorkspace", null, scope);
    }

    static string ResolvePointerPath(Dictionary<string, object> pointer, string field, string relativeValue, string root)
    {
        string raw;
        if (field == "DataWorkspace" || field == "Checkpoint")
            raw = GetString(pointer, field);
        else
            raw = relativeValue;
        if (String.IsNullOrWhiteSpace(raw)) throw new InvalidDataException("The prepared-workspace pointer does not record " + field + ".");
        if (Path.IsPathRooted(raw))
        {
            if (field.EndsWith("Relative", StringComparison.Ordinal))
                throw new InvalidDataException("The prepared-workspace pointer field " + field + " is not relative.");
            return Path.GetFullPath(raw);
        }
        string basePath = Path.GetFullPath(root);
        string combined = Path.GetFullPath(Path.Combine(basePath, raw.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsInside(basePath, combined))
            throw new InvalidDataException("The prepared-workspace pointer field " + field + " escapes its managed root.");
        return combined;
    }

    static void RollBack(string scope, string build, string journal)
    {
        Dictionary<string, object> record;
        try { record = ReadObject(journal); }
        catch (Exception error) { throw new InvalidDataException("The database migration journal cannot be read: " + error.Message); }
        if (record == null) throw new InvalidDataException("The database migration journal is not a JSON object.");
        if (!String.Equals(GetString(record, "Kind"), MigrationJournalKind, StringComparison.Ordinal))
            throw new InvalidDataException("The database migration journal has an unknown Kind.");
        string scopeRoot = TrimPath(Path.GetFullPath(scope));
        string journalPath = Path.GetFullPath(journal);
        if (!IsInside(scopeRoot, journalPath) || String.Equals(TrimPath(journalPath), scopeRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The database migration journal path escapes the prepared scope.");
        string pointerName = GetString(record, "PointerName");
        if (String.IsNullOrWhiteSpace(pointerName)) pointerName = PointerName;
        string pointerPath = JournalPath(scopeRoot, pointerName, "PointerName");
        string pointerBackupName = GetString(record, "PointerBackup");
        bool pointerChanged;
        if (!TryGetBool(record, "PointerChanged", out pointerChanged)) pointerChanged = !String.IsNullOrWhiteSpace(pointerBackupName);
        string pointerBackup = String.IsNullOrWhiteSpace(pointerBackupName) ? null : JournalPath(scopeRoot, pointerBackupName, "PointerBackup");
        string manifestName = GetString(record, "ManifestName");
        if (String.IsNullOrWhiteSpace(manifestName)) manifestName = FileName;
        string manifestBackupName = GetString(record, "ManifestBackup");
        bool manifestExisted;
        if (!TryGetBool(record, "ManifestExisted", out manifestExisted)) manifestExisted = !String.IsNullOrWhiteSpace(manifestBackupName);
        string manifestBackup = String.IsNullOrWhiteSpace(manifestBackupName) ? null : JournalPath(scopeRoot, manifestBackupName, "ManifestBackup");
        if (String.IsNullOrWhiteSpace(build))
        {
            string recordedBuild = GetString(record, "Build");
            if (!String.IsNullOrWhiteSpace(recordedBuild))
            {
                string candidate = Path.GetFullPath(Path.Combine(scopeRoot, recordedBuild));
                if (!IsInside(scopeRoot, candidate) || String.Equals(TrimPath(candidate), scopeRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The database migration journal field Build escapes the prepared scope.");
                build = candidate;
            }
        }
        else
        {
            build = Path.GetFullPath(build);
        }
        string manifestPath = build != null
            ? JournalPath(build, manifestName, "ManifestName")
            : JournalPath(scopeRoot, manifestName, "ManifestName");
        if (pointerChanged)
        {
            if (pointerBackup != null && File.Exists(pointerBackup)) WriteBytesAtomic(pointerPath, File.ReadAllBytes(pointerBackup));
            else if (!File.Exists(pointerPath)) throw new InvalidDataException("The database migration pointer backup is missing; manual recovery is required.");
        }
        if (manifestExisted)
        {
            if (manifestBackup != null && File.Exists(manifestBackup))
            {
                string manifestDirectory = Path.GetDirectoryName(manifestPath);
                if (!String.IsNullOrEmpty(manifestDirectory)) Directory.CreateDirectory(manifestDirectory);
                WriteBytesAtomic(manifestPath, File.ReadAllBytes(manifestBackup));
            }
            else if (!File.Exists(manifestPath)) throw new InvalidDataException("The database migration manifest backup is missing; manual recovery is required.");
        }
        else
        {
            DeleteIfExists(manifestPath);
        }
        DeleteIfExists(pointerBackup);
        DeleteIfExists(manifestBackup);
        DeleteIfExists(journal);
    }

    static string JournalPath(string rootDirectory, string name, string label)
    {
        if (String.IsNullOrWhiteSpace(rootDirectory) || String.IsNullOrWhiteSpace(name))
            throw new InvalidDataException("The database migration journal field " + label + " is empty.");
        string root = TrimPath(Path.GetFullPath(rootDirectory));
        string path;
        try { path = Path.GetFullPath(Path.Combine(root, name)); }
        catch (Exception error) { throw new InvalidDataException("The database migration journal field " + label + " is not a valid path: " + error.Message); }
        if (!IsInside(root, path) || String.Equals(TrimPath(path), root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The database migration journal field " + label + " escapes the prepared scope.");
        return path;
    }

    static int PointerSchema(string scope)
    {
        string pointerPath = Path.Combine(scope, PointerName);
        if (!File.Exists(pointerPath)) return 0;
        try
        {
            Dictionary<string, object> pointer = ReadObject(pointerPath);
            int schema;
            if (pointer != null && TryGetInt(pointer, "SchemaVersion", out schema)) return schema;
        }
        catch (Exception) { }
        return 0;
    }

    static string ReadIdentityFingerprint(string build)
    {
        string identity = Path.Combine(build, "preparation-identity.json");
        if (!File.Exists(identity)) return "";
        try
        {
            Dictionary<string, object> data = ReadObject(identity);
            if (data == null) return "";
            return GetString(data, "DataFingerprint");
        }
        catch (Exception) { return ""; }
    }

    static string RelativeInside(string rootDirectory, string targetPath, string label)
    {
        string root = TrimPath(Path.GetFullPath(rootDirectory));
        string target = TrimPath(Path.GetFullPath(targetPath));
        if (!IsInside(root, target))
            throw new InvalidDataException(label + " is outside its managed root.");
        string relative = target.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (String.IsNullOrWhiteSpace(relative) || relative.StartsWith("..", StringComparison.Ordinal))
            throw new InvalidDataException(label + " is empty or escapes its managed root.");
        return relative;
    }

    static string TrimPath(string path)
    {
        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    static bool IsInside(string root, string path)
    {
        string r = TrimPath(Path.GetFullPath(root));
        string p = TrimPath(Path.GetFullPath(path));
        if (String.Equals(r, p, StringComparison.OrdinalIgnoreCase)) return true;
        return p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith(r + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    static string HashFile(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder builder = new StringBuilder(hash.Length * 2);
            for (int index = 0; index < hash.Length; index++) builder.Append(hash[index].ToString("x2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }
    }

    static Dictionary<string, object> ReadObject(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
        JavaScriptSerializer serializer = new JavaScriptSerializer();
        serializer.MaxJsonLength = 32 * 1024 * 1024;
        return serializer.DeserializeObject(text) as Dictionary<string, object>;
    }

    static string Serialize(Dictionary<string, object> data)
    {
        JavaScriptSerializer serializer = new JavaScriptSerializer();
        serializer.MaxJsonLength = 32 * 1024 * 1024;
        return serializer.Serialize(data);
    }

    static string GetString(Dictionary<string, object> data, string key)
    {
        object value;
        if (data == null || !data.TryGetValue(key, out value) || value == null) return "";
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }

    static bool TryGetInt(Dictionary<string, object> data, string key, out int value)
    {
        value = 0;
        object raw;
        if (data == null || !data.TryGetValue(key, out raw) || raw == null) return false;
        if (raw is int) { value = (int)raw; return true; }
        if (raw is long) { value = checked((int)(long)raw); return true; }
        if (raw is decimal) { value = checked((int)(decimal)raw); return true; }
        return Int32.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    static bool TryGetBool(Dictionary<string, object> data, string key, out bool value)
    {
        value = false;
        object raw;
        if (data == null || !data.TryGetValue(key, out raw) || raw == null) return false;
        if (raw is bool) { value = (bool)raw; return true; }
        return Boolean.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out value);
    }

    static void WriteAtomic(string path, string text)
    {
        WriteBytesAtomic(path, new UTF8Encoding(false).GetBytes(text ?? ""));
    }

    static void WriteBytesAtomic(string path, byte[] bytes)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temporary, bytes ?? new byte[0]);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally
        {
            DeleteIfExists(temporary);
        }
    }

    static void DeleteIfExists(string path)
    {
        if (String.IsNullOrWhiteSpace(path)) return;
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception) { }
    }
}
