// ========================================================================
// FILE: Services/Backup.cs
// PROJECT: SHOUTECH ERP — Backup service + STEI encrypted packages
// Merged: BkpFileInfo, IBkpSvc, SteiModels, SteiCrypto, SteiSvc, BkpServ
// ========================================================================

#nullable enable

using System.Collections.Generic;
using System.Data.Common;
using System.Data;
using System.IO.Compression;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using System;
using Microsoft.Data.Sqlite;
using Npgsql;
using ShouTech.App.Configuration;

namespace ShouTech.App.Services
{

    // ========== BkpFileInfo.cs ==========
/// <summary>
/// Presentation-neutral information about a local ShouTech backup package.
/// </summary>
public sealed class BkpFileInfo
{
    public string FilePath { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public DateTime LastWriteUtc { get; init; }
    public long SizeBytes { get; init; }
    public bool IsValid { get; set; }
    public string Status { get; set; } = string.Empty;
}

    // ========== IBkpSvc.cs ==========
public class BackupResult
    {
        public bool Success { get; set; }
        public string? LocalPath { get; set; }
        public bool Uploaded { get; set; }
        public string? Message { get; set; }
    }

        public class BackupValidationDetail
    {
        public bool IsValid { get; set; }
        public string? FailureReason { get; set; }
    }

    public interface IBkpServ
    {
        Task<string> CreateBackupAsync(string companyCode, CancellationToken ct = default);
	Task<string> CreateBackupAsync(string companyCode, string notes);
        Task RestoreBackupAsync(string backupFilePath, CancellationToken ct = default);
        Task<bool> ValidateBackupAsync(string backupFilePath, CancellationToken ct = default);
        void PerformBackup();
        BackupResult PerformRotatedBackup();
        bool IsBackupDue();
        Task<BackupResult> RunOnlineBackupCycleAsync(bool force = false, CancellationToken ct = default);
        Task<bool> TryUploadRotatedBackupsAsync(CancellationToken ct = default);

        List<BkpFileInfo> ListBackups(string companyCode);
        Task<BackupValidationDetail> ValidateBackupDetailedAsync(string backupFilePath, CancellationToken ct = default);
        string GetBackupDirectory(string companyCode);
    }

    // ========== SteiModels.cs ==========
internal sealed class SteiManifest
{
    public string Format { get; set; } = "SHOUTECH-STEI";
    public int FormatVersion { get; set; } = 1;
    public int SchemaVersion { get; set; } = 1;
    public string PackageId { get; set; } = Guid.NewGuid().ToString("D");
    public string ExportedAtUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");
    public string ExportedLocal { get; set; } = DateTimeOffset.Now.ToString("O");
    public string ExportedByUserId { get; set; } = "";
    public string ExportedByUserName { get; set; } = "";
    public string SourceCompanyId { get; set; } = "";
    public string SourceCompanyCode { get; set; } = "";
    public string SourceCompanyName { get; set; } = "";
    public string SourceDatabaseName { get; set; } = "";
    public string SourceDatabaseProvider { get; set; } = "";
    public string TargetDatabaseName { get; set; } = "";
    public string TargetDatabaseProvider { get; set; } = "";
    public string ApplicationVersion { get; set; } = "";
    public string DataScope { get; set; } = "CompanyData";
    public int TableCount { get; set; }
    public long RowCount { get; set; }
    public string PayloadHash { get; set; } = "";
    public string SignatureAlgorithm { get; set; } = "RSA-PSS-SHA256";
    public string Signature { get; set; } = "";
    public string SigningKeyFingerprint { get; set; } = "";
    public string EncryptionAlgorithm { get; set; } = "AES-256-GCM";
    public string KeyDerivation { get; set; } = "PBKDF2-SHA256";
    public string Salt { get; set; } = "";
    public int Iterations { get; set; } = 310_000;
    public string Nonce { get; set; } = "";
    public List<string> ExcludedTables { get; set; } = new();
}

internal sealed class SteiPackage
{
    public SteiManifest Manifest { get; set; } = new();
    public Dictionary<string, List<Dictionary<string, JsonElement>>> Tables { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

internal sealed record SteiResult(bool Success, bool Partial, long Rows, long FailedRows, int Tables, int FailedTables, IReadOnlyList<string> Errors, string Message);

    // ========== SteiCrypto.cs ==========
internal static class SteiCrypto
{
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int SaltSize = 16;
    private const int Iterations = 310_000;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static (byte[] Cipher, byte[] Salt, byte[] Nonce, byte[] Tag) Encrypt(byte[] plain, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var key = DeriveKey(password, salt, Iterations);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag);
        CryptographicOperations.ZeroMemory(key);
        return (cipher, salt, nonce, tag);
    }

    public static byte[] Decrypt(byte[] cipher, string password, byte[] salt, byte[] nonce, byte[] tag)
    {
        var key = DeriveKey(password, salt, Iterations);
        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, cipher, tag, plain);
            return plain;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    public static byte[] DeriveKey(string password, byte[] salt, int iterations)
        => Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, KeySize);

    public static RSA LoadSigningKey()
    {
        var dir = AppPaths.Security;
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "stei-signing.key");
        var rsa = RSA.Create(3072);
        if (File.Exists(path))
        {
            var protectedBlob = File.ReadAllBytes(path);
            var blob = ProtectedData.Unprotect(protectedBlob, null, DataProtectionScope.CurrentUser);
            rsa.ImportPkcs8PrivateKey(blob, out _);
            CryptographicOperations.ZeroMemory(blob);
            return rsa;
        }

        var pkcs8 = rsa.ExportPkcs8PrivateKey();
        var protectedKey = ProtectedData.Protect(pkcs8, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(path, protectedKey);
        CryptographicOperations.ZeroMemory(pkcs8);
        return rsa;
    }

    public static byte[] ExportPublicKey(RSA rsa) => rsa.ExportSubjectPublicKeyInfo();

    public static byte[] Sign(RSA rsa, byte[] data)
        => rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);

    public static bool Verify(byte[] publicKey, byte[] data, byte[] signature)
    {
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(publicKey, out _);
        return rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
    }

    public static string Fingerprint(byte[] publicKey)
        => Convert.ToHexString(SHA256.HashData(publicKey)).ToLowerInvariant();

    public static byte[] Serialize(object value) => JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
}

    // ========== SteiSvc.cs ==========
internal static class SteiSvc
{
    private const string Magic = "SHOUTECH-STEI\n";
    private static readonly JsonSerializerOptions ManifestJsonOptions = new() { WriteIndented = true };
    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "sqlite_sequence", "companies", "users", "roles", "permissions", "user_roles", "role_permissions",
        "permission_groups", "user_permissions", "journal_audit_events"
    };

    public static async Task<SteiResult> ExportAsync(string outputPath, string password, IProgress<(long done, long total)>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("A package password is required.", nameof(password));
        if (string.IsNullOrWhiteSpace(outputPath))
            throw new ArgumentException("An output path is required.", nameof(outputPath));

        var provider = DatabaseRuntime.GetProvider();
        var cs = DatabaseRuntime.GetConnectionString() ?? throw new InvalidOperationException("The current database connection is not configured.");
        await using var db = CreateConnection(provider, cs);
        await db.OpenAsync(ct);

        var manifest = BuildManifest(provider);
        var package = new SteiPackage { Manifest = manifest };
        var tables = await GetTablesAsync(db, provider, ct);
        var total = 0L;
        var errors = new List<string>();

        foreach (var table in tables)
        {
            ct.ThrowIfCancellationRequested();
            if (Excluded.Contains(table))
                continue;
            var columns = await GetColumnsAsync(db, provider, table, ct);
            if (columns.Count == 0)
                continue;
            var rows = await ReadRowsAsync(db, provider, table, columns, progress, total, ct);
            if (rows.Count == 0)
                continue;
            package.Tables[table] = rows;
            total += rows.Count;
        }

        manifest.TableCount = package.Tables.Count;
        manifest.RowCount = total;
        manifest.ExcludedTables = Excluded.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        var payload = SteiCrypto.Serialize(package.Tables);
        manifest.PayloadHash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();

        using var signingKey = SteiCrypto.LoadSigningKey();
        var publicKey = SteiCrypto.ExportPublicKey(signingKey);
        manifest.SigningKeyFingerprint = SteiCrypto.Fingerprint(publicKey);

        // Encryption metadata is part of the signed manifest. Populate it first.
        var encrypted = SteiCrypto.Encrypt(payload, password);
        manifest.Salt = Convert.ToBase64String(encrypted.Salt);
        manifest.Nonce = Convert.ToBase64String(encrypted.Nonce);
        manifest.Iterations = 310_000;

        var signatureData = BuildSignatureData(manifest, payload);
        manifest.Signature = Convert.ToBase64String(SteiCrypto.Sign(signingKey, signatureData));

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        await WriteContainerAsync(outputPath, manifest, encrypted.Cipher, encrypted.Tag, publicKey, ct);
        progress?.Report((total, total));
        return new SteiResult(true, false, total, 0, package.Tables.Count, 0, errors, "Export completed successfully.");
    }

    public static async Task<SteiResult> ImportAsync(string inputPath, string password, bool simulation, IProgress<(long done, long total)>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("A package password is required.", nameof(password));
        var container = await ReadContainerAsync(inputPath, ct);
        var manifest = container.Manifest;
        ValidateManifest(manifest);

        var publicKey = container.PublicKey;
        var fingerprint = SteiCrypto.Fingerprint(publicKey);
        if (!string.Equals(fingerprint, manifest.SigningKeyFingerprint, StringComparison.OrdinalIgnoreCase))
            throw new CryptographicException("The STEI signing key fingerprint does not match the manifest.");

        var payload = SteiCrypto.Decrypt(container.Cipher, password, Convert.FromBase64String(manifest.Salt), Convert.FromBase64String(manifest.Nonce), container.Tag);
        var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(hash), Encoding.UTF8.GetBytes(manifest.PayloadHash)))
            throw new CryptographicException("The STEI payload hash does not match the manifest.");
        var signatureData = BuildSignatureData(manifest, payload);
        if (!SteiCrypto.Verify(publicKey, signatureData, Convert.FromBase64String(manifest.Signature)))
            throw new CryptographicException("The STEI digital signature is invalid.");

        var tables = JsonSerializer.Deserialize<Dictionary<string, List<Dictionary<string, JsonElement>>>>(payload)
                     ?? throw new InvalidDataException("The STEI payload is empty or invalid.");

        var provider = DatabaseRuntime.GetProvider();
        var cs = DatabaseRuntime.GetConnectionString() ?? throw new InvalidOperationException("The target database connection is not configured.");
        await using var db = CreateConnection(provider, cs);
        await db.OpenAsync(ct);

        var targetTables = new HashSet<string>(await GetTablesAsync(db, provider, ct), StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var done = 0L;
        var total = 0L;
        foreach (var rows in tables.Values)
            total += rows.Count;
        var failedRows = 0L;
        var failedTables = 0;

        if (simulation)
        {
            foreach (var pair in tables)
            {
                ct.ThrowIfCancellationRequested();
                if (!targetTables.Contains(pair.Key))
                {
                    failedTables++;
                    errors.Add($"Table not found in target database: {pair.Key}");
                    continue;
                }
                var columns = await GetColumnsAsync(db, provider, pair.Key, ct);
                foreach (var row in pair.Value)
                {
                    if (row.Keys.Any(k => !columns.Contains(k, StringComparer.OrdinalIgnoreCase)))
                    {
                        failedRows++;
                        errors.Add($"Column mismatch in table {pair.Key}.");
                    }
                    done++;
                    progress?.Report((done, total));
                }
            }
            var partialSim = failedRows > 0 || failedTables > 0;
            return new SteiResult(!partialSim, partialSim, total, failedRows, tables.Count, failedTables, errors, partialSim ? "Simulation found issues." : "Simulation completed successfully.");
        }

        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            foreach (var pair in tables)
            {
                ct.ThrowIfCancellationRequested();
                if (!targetTables.Contains(pair.Key))
                {
                    failedTables++;
                    errors.Add($"Table not found in target database: {pair.Key}");
                    continue;
                }
                var columns = await GetColumnsAsync(db, provider, pair.Key, ct);
                if (columns.Count == 0)
                {
                    failedTables++;
                    errors.Add($"No compatible columns found: {pair.Key}");
                    continue;
                }

                foreach (var row in pair.Value)
                {
                    try
                    {
                        var valid = row.Keys.All(k => columns.Contains(k, StringComparer.OrdinalIgnoreCase));
                        if (!valid) throw new InvalidDataException($"Column mismatch in {pair.Key}.");
                        RemapCompanyId(row, manifest.SourceCompanyId, AppState.CurrentUser?.CompanyId);
                        await InsertIgnoreAsync(db, tx, provider, pair.Key, row, columns, ct);
                    }
                    catch (Exception ex)
                    {
                        failedRows++;
                        errors.Add($"{pair.Key}: {ex.Message}");
                    }
                    done++;
                    progress?.Report((done, total));
                }
            }

            if (failedRows > 0 || failedTables > 0)
                await tx.RollbackAsync(ct);
            else
                await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }

        var partial = failedRows > 0 || failedTables > 0;
        return new SteiResult(!partial, partial, total - failedRows, failedRows, tables.Count, failedTables, errors, partial ? "Import completed with issues; no database changes were committed." : "Import completed successfully.");
    }

    private static SteiManifest BuildManifest(string provider)
    {
        var now = DateTimeOffset.Now;
        var user = AppState.CurrentUser;
        return new SteiManifest
        {
            ExportedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
            ExportedLocal = now.ToString("O"),
            ExportedByUserId = user?.Id ?? "",
            ExportedByUserName = !string.IsNullOrWhiteSpace(user?.FullName) ? user!.FullName : user?.Username ?? Environment.UserName,
            SourceCompanyId = user?.CompanyId ?? "",
            SourceCompanyCode = AppState.CurrentUser?.CompanyId ?? "",
            SourceCompanyName = AppState.CurrentCompanyDisplayName,
            SourceDatabaseName = GetDatabaseName(provider),
            SourceDatabaseProvider = provider,
            TargetDatabaseName = GetDatabaseName(provider),
            TargetDatabaseProvider = provider,
            ApplicationVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "",
            DataScope = "CompanyData"
        };
    }

    private static byte[] BuildSignatureData(SteiManifest manifest, byte[] payload)
    {
        var original = manifest.Signature;
        manifest.Signature = "";
        var json = SteiCrypto.Serialize(manifest);
        manifest.Signature = original;
        return SHA256.HashData(json.Concat(SHA256.HashData(payload)).ToArray());
    }

    private static async Task WriteContainerAsync(string path, SteiManifest manifest, byte[] cipher, byte[] tag, byte[] publicKey, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: true);
        await WriteTextAsync(zip, "manifest.json", JsonSerializer.Serialize(manifest, ManifestJsonOptions), ct);
        await WriteBytesAsync(zip, "payload.bin", cipher, ct);
        await WriteBytesAsync(zip, "payload.tag", tag, ct);
        await WriteBytesAsync(zip, "signing-public.key", publicKey, ct);
        await WriteTextAsync(zip, "format.txt", Magic, ct);
    }

    private static async Task<(SteiManifest Manifest, byte[] Cipher, byte[] Tag, byte[] PublicKey)> ReadContainerAsync(string path, CancellationToken ct)
    {
        if (!string.Equals(Path.GetExtension(path), ".stei", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only .stei files are accepted by the ShouTech data exchange engine.");
        using var zip = ZipFile.OpenRead(path);
        var format = await ReadTextAsync(zip, "format.txt", ct);
        if (!string.Equals(format, Magic, StringComparison.Ordinal))
            throw new InvalidDataException("The selected file is not a valid ShouTech STEI package.");
        var manifest = JsonSerializer.Deserialize<SteiManifest>(await ReadTextAsync(zip, "manifest.json", ct)) ?? throw new InvalidDataException("Missing STEI manifest.");
        return (manifest, await ReadBytesAsync(zip, "payload.bin", ct), await ReadBytesAsync(zip, "payload.tag", ct), await ReadBytesAsync(zip, "signing-public.key", ct));
    }

    private static void ValidateManifest(SteiManifest m)
    {
        if (!string.Equals(m.Format, "SHOUTECH-STEI", StringComparison.Ordinal)) throw new InvalidDataException("Invalid STEI format.");
        if (m.FormatVersion != 1) throw new InvalidDataException($"Unsupported STEI format version: {m.FormatVersion}.");
        if (m.SchemaVersion != 1) throw new InvalidDataException($"Unsupported STEI schema version: {m.SchemaVersion}.");
        if (!string.Equals(m.EncryptionAlgorithm, "AES-256-GCM", StringComparison.Ordinal)) throw new CryptographicException("Unsupported STEI encryption.");
        if (!string.Equals(m.SignatureAlgorithm, "RSA-PSS-SHA256", StringComparison.Ordinal)) throw new CryptographicException("Unsupported STEI signature algorithm.");
    }

    private static DbConnection CreateConnection(string provider, string connectionString)
        => DatabaseRuntime.IsSqlite(provider) ? new SqliteConnection(DatabaseRuntime.NormalizeSqliteConnectionString(connectionString)) : new NpgsqlConnection(connectionString);

    private static string GetDatabaseName(string provider)
    {
        try
        {
            var cs = DatabaseRuntime.GetConnectionString();
            if (DatabaseRuntime.IsSqlite(provider)) return Path.GetFileName(DatabaseRuntime.GetSqliteDataSource(cs) ?? "-");
            if (DatabaseRuntime.IsPostgreSql(provider)) return new NpgsqlConnectionStringBuilder(cs).Database ?? "-";
        }
        catch { }
        return "-";
    }

    private static async Task<List<string>> GetTablesAsync(DbConnection db, string provider, CancellationToken ct)
    {
        var sql = DatabaseRuntime.IsSqlite(provider)
            ? "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;"
            : "SELECT table_name FROM information_schema.tables WHERE table_schema='public' AND table_type='BASE TABLE' ORDER BY table_name;";
        return await ReadSingleColumnAsync(db, sql, ct);
    }

    private static async Task<List<string>> GetColumnsAsync(DbConnection db, string provider, string table, CancellationToken ct)
    {
        var sql = DatabaseRuntime.IsSqlite(provider)
            ? "PRAGMA table_info(\"" + table.Replace("\"", "\"\"") + "\");"
            : "SELECT column_name FROM information_schema.columns WHERE table_schema='public' AND table_name=@table ORDER BY ordinal_position;";
        await using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        if (!DatabaseRuntime.IsSqlite(provider)) AddParameter(cmd, "@table", table);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var result = new List<string>();
        while (await reader.ReadAsync(ct)) result.Add(reader.GetString(DatabaseRuntime.IsSqlite(provider) ? 1 : 0));
        return result;
    }

    private static async Task<List<Dictionary<string, JsonElement>>> ReadRowsAsync(DbConnection db, string provider, string table, List<string> columns, IProgress<(long done, long total)>? progress, long done, CancellationToken ct)
    {
        var qtable = Quote(table);
        var where = columns.Contains("company_id", StringComparer.OrdinalIgnoreCase) ? " WHERE company_id=@company" : "";
        await using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT * FROM {qtable}{where};";
        if (where.Length > 0) AddParameter(cmd, "@company", AppState.CurrentCompanyCode ?? "");
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<Dictionary<string, JsonElement>>();
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = ToJsonElement(reader.IsDBNull(i) ? null : reader.GetValue(i));
            rows.Add(row);
            progress?.Report((done + rows.Count, 0));
        }
        return rows;
    }

    private static void RemapCompanyId(Dictionary<string, JsonElement> row, string sourceCompanyId, string? targetCompanyId)
    {
        if (string.IsNullOrWhiteSpace(targetCompanyId) || string.IsNullOrWhiteSpace(sourceCompanyId))
            return;
        var key = row.Keys.FirstOrDefault(k => string.Equals(k, "company_id", StringComparison.OrdinalIgnoreCase));
        if (key is null || row[key].ValueKind != JsonValueKind.String)
            return;
        if (string.Equals(row[key].GetString(), sourceCompanyId, StringComparison.OrdinalIgnoreCase))
            row[key] = JsonSerializer.SerializeToElement(targetCompanyId);
    }

    private static async Task InsertIgnoreAsync(DbConnection db, DbTransaction tx, string provider, string table, Dictionary<string, JsonElement> row, List<string> columns, CancellationToken ct)
    {
        var selected = columns.Where(c => row.ContainsKey(c)).ToList();
        if (selected.Count == 0) return;
        var names = string.Join(",", selected.Select(Quote));
        var pars = string.Join(",", selected.Select((_, i) => "@p" + i));
        var prefix = DatabaseRuntime.IsSqlite(provider) ? "INSERT OR IGNORE" : "INSERT";
        var suffix = DatabaseRuntime.IsPostgreSql(provider) ? " ON CONFLICT DO NOTHING" : "";
        await using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"{prefix} INTO {Quote(table)} ({names}) VALUES ({pars}){suffix};";
        for (var i = 0; i < selected.Count; i++) AddParameter(cmd, "@p" + i, FromJson(row[selected[i]]));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static JsonElement ToJsonElement(object? value)
    {
        if (value is byte[] bytes) return JsonSerializer.SerializeToElement(new { __binary = Convert.ToBase64String(bytes) });
        return JsonSerializer.SerializeToElement(value);
    }

    private static object? FromJson(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Null) return DBNull.Value;
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("__binary", out var b)) return Convert.FromBase64String(b.GetString() ?? "");
        return e.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number when e.TryGetInt64(out var l) => l,
            JsonValueKind.Number when e.TryGetDecimal(out var d) => d,
            JsonValueKind.String => e.GetString(),
            _ => e.GetRawText()
        };
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
    private static void AddParameter(DbCommand cmd, string name, object? value) { var p = cmd.CreateParameter(); p.ParameterName = name; p.Value = value ?? DBNull.Value; cmd.Parameters.Add(p); }

    private static async Task<List<string>> ReadSingleColumnAsync(DbConnection db, string sql, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand(); cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<string>();
        while (await reader.ReadAsync(ct)) list.Add(reader.GetString(0));
        return list;
    }

    private static async Task WriteTextAsync(ZipArchive zip, string name, string text, CancellationToken ct) => await WriteBytesAsync(zip, name, Encoding.UTF8.GetBytes(text), ct);
    private static async Task WriteBytesAsync(ZipArchive zip, string name, byte[] data, CancellationToken ct)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        await using var s = entry.Open();
        await s.WriteAsync(data, ct);
    }
    private static async Task<string> ReadTextAsync(ZipArchive zip, string name, CancellationToken ct) => Encoding.UTF8.GetString(await ReadBytesAsync(zip, name, ct));
    private static async Task<byte[]> ReadBytesAsync(ZipArchive zip, string name, CancellationToken ct)
    {
        var entry = zip.GetEntry(name) ?? throw new InvalidDataException($"Missing STEI entry: {name}");
        await using var s = entry.Open();
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms, ct);
        return ms.ToArray();
    }
}

    // ========== BkpServ.cs ==========
/// <summary>
    /// Enterprise backup service (placeholder for real encrypted backup engine).
    /// </summary>
    public sealed class BkpServ : IBkpServ
    {
        private readonly ILicServ? _lic;
        private readonly IPermServ? _perm;
        private readonly ILogServ _log;
        private readonly IDevInfoSv? _devInfo;
        private readonly ISyncServ? _sync;

        public BkpServ(ILicServ lic, IPermServ perm, ILogServ log)
        {
            _lic = lic;
            _perm = perm;
            _log = log;
        }

        public BkpServ(ILogServ log, IDevInfoSv devInfo, ISyncServ sync)
        {
            _log = log;
            _devInfo = devInfo;
            _sync = sync;
        }

		public Task<string> CreateBackupAsync(string companyCode, string notes)
            => CreateBackupAsync(companyCode, CancellationToken.None);

        public async Task<string> CreateBackupAsync(string companyCode, CancellationToken ct = default)
        {
            if (_lic != null)
                await _lic.EnsureCanWriteAsync(ct);

            if (_perm != null && !_perm.Has(PermKey.SysBackup))
                throw new UnauthorizedAccessException("You do not have permission to create backups.");

            if (string.IsNullOrWhiteSpace(companyCode))
                throw new ArgumentException("Company code is required.");

            var root = AppPaths.CompanyBackup(companyCode);

            Directory.CreateDirectory(root);

            var fileName = $"{companyCode}_FULL_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.bak";
            var fullPath = Path.Combine(root, fileName);

            // TODO: ØªÙ†ÙÙŠØ° Ø§Ù„Ù†Ø³Ø® Ø§Ù„Ø­Ù‚ÙŠÙ‚ÙŠ + Ø§Ù„ØªØ´ÙÙŠØ± AES-256
            await File.WriteAllTextAsync(fullPath, $"ShouTech Backup Placeholder - {DateTime.UtcNow:O}", ct);

            _log.LogInfo("Backup", $"Backup created: {fullPath}");
            return fullPath;
        }

        public async Task RestoreBackupAsync(string backupFilePath, CancellationToken ct = default)
        {
            if (_lic != null)
                await _lic.EnsureCanWriteAsync(ct);

            if (_perm != null && !_perm.Has(PermKey.SysBackup))
                throw new UnauthorizedAccessException("You do not have permission to restore backups.");

            if (!File.Exists(backupFilePath))
                throw new FileNotFoundException("Backup file not found.", backupFilePath);

            // TODO: ÙÙƒ Ø§Ù„ØªØ´ÙÙŠØ± + Ø§Ù„Ø§Ø³ØªØ¹Ø§Ø¯Ø© Ø§Ù„Ø­Ù‚ÙŠÙ‚ÙŠØ©
            await Task.Yield();
            _log.LogInfo("Backup", $"Restore requested: {backupFilePath}");
        }

        public async Task<bool> ValidateBackupAsync(string backupFilePath, CancellationToken ct = default)
        {
            await Task.Yield();
            return File.Exists(backupFilePath);
        }

        public void PerformBackup()
        {
            _ = CreateBackupAsync("001");
        }

        public BackupResult PerformRotatedBackup()
        {
            try
            {
                var task = CreateBackupAsync("001");
                var path = task.GetAwaiter().GetResult();
                return new BackupResult { Success = true, LocalPath = path };
            }
            catch (Exception ex)
            {
                _log.LogError("Backup", "PerformRotatedBackup failed", ex);
                return new BackupResult { Success = false, Message = ex.Message };
            }
        }

        public bool IsBackupDue() => false;

        public async Task<BackupResult> RunOnlineBackupCycleAsync(bool force = false, CancellationToken ct = default)
        {
            try
            {
                var path = await CreateBackupAsync("001", ct);
                return new BackupResult { Success = true, LocalPath = path, Uploaded = false };
            }
            catch (Exception ex)
            {
                _log.LogError("Backup", "RunOnlineBackupCycleAsync failed", ex);
                return new BackupResult { Success = false, Message = ex.Message };
            }
        }

        public Task<bool> TryUploadRotatedBackupsAsync(CancellationToken ct = default)
        {
            return Task.FromResult(false);
        }

        // ═══════════════════════════════════════════════════════════
        // v0.2.0 additions — required by BkpWin (v0.1.7 UI)
        // ═══════════════════════════════════════════════════════════

        public System.Collections.Generic.List<BkpFileInfo> ListBackups(string companyCode)
        {
            var result = new System.Collections.Generic.List<BkpFileInfo>();
            try
            {
                var dir = GetBackupDirectory(companyCode);
                if (!System.IO.Directory.Exists(dir))
                    return result;

                foreach (var file in System.IO.Directory.GetFiles(dir, "*.stbk"))
                {
                    var fi = new System.IO.FileInfo(file);
                    result.Add(new BkpFileInfo
                    {
                        FilePath = fi.FullName,
                        FileName = fi.Name,
                        SizeBytes = fi.Length,
                        LastWriteUtc = fi.LastWriteTimeUtc,
                        IsValid = false,
                        Status = "NotValidated"
                    });
                }
            }
            catch { }
            return result;
        }

        public async System.Threading.Tasks.Task<BackupValidationDetail> ValidateBackupDetailedAsync(
            string backupFilePath,
            System.Threading.CancellationToken ct = default)
        {
            var detail = new BackupValidationDetail();
            try
            {
                if (string.IsNullOrWhiteSpace(backupFilePath) || !System.IO.File.Exists(backupFilePath))
                {
                    detail.IsValid = false;
                    detail.FailureReason = "Backup file not found.";
                    return detail;
                }

                detail.IsValid = await ValidateBackupAsync(backupFilePath, ct);
                if (!detail.IsValid)
                    detail.FailureReason = "Backup integrity validation failed.";
            }
            catch (System.Exception ex)
            {
                detail.IsValid = false;
                detail.FailureReason = ex.Message;
            }
            return detail;
        }

        public string GetBackupDirectory(string companyCode)
        {
            try
            {
                var dir = AppPaths.CompanyBackup(companyCode);

                System.IO.Directory.CreateDirectory(dir);
                return dir;
            }
            catch
            {
                return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backups");
            }
        }
	}

}
