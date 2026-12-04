// ========================================================================
// FILE: Services/Trial.cs
// PROJECT: SHOUTECH ERP — 15-day empty demo trial (owner directive
//          2026-12-02; study: docs/DEMO_TRIAL_STUDY.md)
//
// The trial is an entitlement SOURCE inside the existing chain
// (Dongle → LicenseFile → Online → Trial → DevMode), never a
// parallel licensing system. The demo starts empty — the trial
// grants full features on the user's own fresh company — and
// turns off after 15 days into the existing view-only demo state.
//
// Anti-reset design (study): the trial record is an RSA-PSS-signed
// envelope (license shape) signed with the per-installation key,
// bound to the device fingerprint, kept in three redundant copies
// (DPAPI-protected store, app-data copy, company database).
// Evaluation merges every readable copy — earliest signed start
// wins, latest last-seen wins, all copies rewritten converged —
// so deleting one copy restarts nothing. Effective time is
// max(now, lastSeen): turning the clock back never extends the
// trial. A present copy that fails verification with no valid
// copy beside it fails safe to EXPIRED, never to a fresh trial.
// Zero copies anywhere is the genuine first run.
//
// Honest limit (study): a desktop program cannot be made
// uncrackable. This makes casual resetting fail and real cracking
// deliberate, skilled work — signed, device-bound, tamper-evident.
// ========================================================================

#nullable enable

using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Npgsql;
using ShouTech.App.Common;
using ShouTech.App.Configuration;
using ShouTech.Domain;

namespace ShouTech.App.Services
{
    /// <summary>The signed trial payload. Serialized once, signed
    /// verbatim, carried in a LicenseEnvelope — a trial record means
    /// the same thing however it was stored.</summary>
    public sealed class TrialPayload
    {
        public string TrialId { get; set; } = string.Empty;
        public Dictionary<string, string> Fingerprint { get; set; } = new();
        public DateTime StartedUtc { get; set; }
        public DateTime ExpiresUtc { get; set; }
        public DateTime LastSeenUtc { get; set; }
        public long Seq { get; set; }
    }

    public enum TrialState
    {
        NotStarted,
        Active,
        Expired,
        Tampered,
        ForeignDevice
    }

    public sealed record TrialEvaluation(
        TrialState State,
        TrialPayload? Payload,
        DateTime EffectiveNowUtc,
        string? FailureCode)
    {
        public int DaysRemaining => Payload is null
            ? 0
            : Math.Max(0, (int)Math.Ceiling((Payload.ExpiresUtc - EffectiveNowUtc).TotalDays));
    }

    /// <summary>
    /// The redundant trial-record store. File copies: the
    /// DPAPI-protected security store and the plain app-data copy;
    /// the company-database copy is merged by the provider when a
    /// company is bound (TrialDbStore). All seams (paths, key,
    /// fingerprint, clock) are injectable for the harness.
    /// </summary>
    public sealed class TrialStore
    {
        public const int TrialDays = 15;

        private readonly string _securityPath;
        private readonly string _appDataPath;
        private readonly InstallationKeyStore _keyStore;
        private readonly FingerprintSvc _fingerprint;
        private readonly Func<DateTime> _clock;

        public TrialStore(
            InstallationKeyStore keyStore,
            FingerprintSvc fingerprint,
            string? securityPath = null,
            string? appDataPath = null,
            Func<DateTime>? clock = null)
        {
            _keyStore = keyStore;
            _fingerprint = fingerprint;
            _securityPath = securityPath ?? Path.Combine(AppPaths.Security, "trial.dat");
            _appDataPath = appDataPath ?? Path.Combine(AppPaths.Cfg, "trial.json");
            _clock = clock ?? (() => DateTime.UtcNow);
        }

        public string SecurityPath => _securityPath;
        public string AppDataPath => _appDataPath;

        /// <summary>Evaluates the trial from every readable copy
        /// (the database copy, when supplied, joins the merge).
        /// Side effect: all file copies are rewritten converged, so
        /// a deleted copy is restored from its survivors and
        /// last-seen only ever moves forward.</summary>
        public TrialEvaluation Evaluate(string? dbEnvelopeJson = null, bool createIfMissing = true)
        {
            var now = _clock();
            var device = _fingerprint.Collect();

            var copies = new List<string?>();
            copies.Add(ReadSecurityCopy());
            copies.Add(ReadPlainCopy(_appDataPath));
            if (!string.IsNullOrWhiteSpace(dbEnvelopeJson))
                copies.Add(dbEnvelopeJson);

            var valid = new List<TrialPayload>();
            var tamperedPresent = false;
            var anyPresent = false;

            foreach (var copy in copies)
            {
                if (string.IsNullOrWhiteSpace(copy))
                    continue;
                anyPresent = true;
                var payload = TryVerify(copy);
                if (payload is null)
                {
                    tamperedPresent = true;
                    continue;
                }
                valid.Add(payload);
            }

            var applicable = valid
                .Where(p => FingerprintMatcher.Evaluate(p.Fingerprint, device.Components).Kind != FpMatchKind.Mismatch)
                .ToList();

            if (applicable.Count == 0)
            {
                if (valid.Count > 0)
                {
                    // Signed records exist, but for another device:
                    // a copied trial never starts here.
                    return new TrialEvaluation(TrialState.ForeignDevice, null, now, ErrorCodes.LicenseBindingMismatch);
                }

                if (tamperedPresent || anyPresent)
                {
                    // Something was here and does not verify: fail
                    // safe to expired, never to a fresh trial.
                    AppHost.Errors.Report(
                        ErrorCodes.TrialTampered,
                        new InvalidOperationException("A trial record is present but does not verify."),
                        "Trial.Evaluate");
                    return new TrialEvaluation(TrialState.Tampered, null, now, ErrorCodes.TrialTampered);
                }

                if (!createIfMissing)
                    return new TrialEvaluation(TrialState.NotStarted, null, now, null);

                // Genuine first run: start the trial.
                var started = new TrialPayload
                {
                    TrialId = Guid.NewGuid().ToString("N"),
                    Fingerprint = new Dictionary<string, string>(device.Components),
                    StartedUtc = now,
                    ExpiresUtc = now.AddDays(TrialDays),
                    LastSeenUtc = now,
                    Seq = 1
                };
                WriteCopies(started);
                return new TrialEvaluation(TrialState.Active, started, now, null);
            }

            // Merge: earliest signed start wins (a later copy can
            // never restart the clock), latest last-seen wins.
            var start = applicable.Min(p => p.StartedUtc);
            var lastSeen = applicable.Max(p => p.LastSeenUtc);
            var merged = new TrialPayload
            {
                TrialId = applicable.OrderBy(p => p.StartedUtc).First().TrialId,
                Fingerprint = new Dictionary<string, string>(device.Components),
                StartedUtc = start,
                ExpiresUtc = start.AddDays(TrialDays),
                LastSeenUtc = lastSeen > now ? lastSeen : now,
                Seq = applicable.Max(p => p.Seq) + 1
            };

            // Effective time never goes backwards: a rolled-back
            // clock evaluates at last-seen, so it buys no time.
            var effectiveNow = merged.LastSeenUtc;

            WriteCopies(merged);

            return effectiveNow >= merged.ExpiresUtc
                ? new TrialEvaluation(TrialState.Expired, merged, effectiveNow, ErrorCodes.TrialExpired)
                : new TrialEvaluation(TrialState.Active, merged, effectiveNow, null);
        }

        /// <summary>The current signed envelope for the database
        /// copy, after evaluation has converged the record.</summary>
        public string? CurrentEnvelopeJson()
            => ReadPlainCopy(_appDataPath) ?? ReadSecurityCopy();

        private TrialPayload? TryVerify(string envelopeJson)
        {
            // The trial record is an encrypted v2 envelope bound to
            // this device (ActivationCore): tampering or a copied
            // record from another device decrypts to nothing.
            string? json;
            using (var rsa = RSA.Create())
            {
                rsa.ImportFromPem(_keyStore.PublicKeyPem);
                json = ActivationCore.TryOpenEncrypted(envelopeJson, rsa, out _);
            }
            if (json is null)
                return null;
            try
            {
                return JsonSerializer.Deserialize<TrialPayload>(json, JsonDefs.AppSetngRead);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private string Sign(TrialPayload payload)
        {
            var json = JsonSerializer.Serialize(payload, JsonDefs.AppSetngRead);
            return ActivationCore.EncryptLicense(
                json, _keyStore.Key,
                ActivationCore.InstallationIdOf(_keyStore.Key), payload.Fingerprint);
        }

        private void WriteCopies(TrialPayload payload)
        {
            var envelope = Sign(payload);
            WritePlainCopy(_appDataPath, envelope);
            WriteSecurityCopy(envelope);
        }

        private static string? ReadPlainCopy(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (Exception ex)
            {
                AppHost.Errors.Report(ErrorCodes.TrialTampered, ex, "Trial.ReadPlainCopy");
                return null;
            }
        }

        private static void WritePlainCopy(string path, string envelope)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(path, envelope);
            }
            catch (Exception ex)
            {
                AppHost.Errors.Report(ErrorCodes.LicenseCheckFailed, ex, "Trial.WritePlainCopy");
            }
        }

        private string? ReadSecurityCopy()
        {
            try
            {
                if (!File.Exists(_securityPath))
                    return null;
                var raw = File.ReadAllBytes(_securityPath);
                var plain = Unprotect(raw);
                return plain is null ? Encoding.UTF8.GetString(raw) : Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex)
            {
                AppHost.Errors.Report(ErrorCodes.TrialTampered, ex, "Trial.ReadSecurityCopy");
                return null;
            }
        }

        private void WriteSecurityCopy(string envelope)
        {
            try
            {
                var dir = Path.GetDirectoryName(_securityPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var bytes = Encoding.UTF8.GetBytes(envelope);
                File.WriteAllBytes(_securityPath, Protect(bytes));
            }
            catch (Exception ex)
            {
                AppHost.Errors.Report(ErrorCodes.LicenseCheckFailed, ex, "Trial.WriteSecurityCopy");
            }
        }

        // DPAPI calls isolated in their own methods (the
        // InstallationKeyStore pattern): a method that merely
        // references ProtectedData cannot JIT where the Windows-only
        // assembly is absent.
        private static byte[] Protect(byte[] plain)
            => OperatingSystem.IsWindows() ? ProtectWindows(plain) : plain;

        private static byte[] ProtectWindows(byte[] plain)
            => ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);

        private static byte[]? Unprotect(byte[] stored)
        {
            try
            {
                return OperatingSystem.IsWindows() ? UnprotectWindows(stored) : stored;
            }
            catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException)
            {
                return null;
            }
        }

        private static byte[] UnprotectWindows(byte[] stored)
            => ProtectedData.Unprotect(stored, null, DataProtectionScope.CurrentUser);
    }

    /// <summary>
    /// The company-database trial copy (migration 145,
    /// trial_state). Read/written only while a company is bound;
    /// a missing table (pre-migration database) reads as absent.
    /// The copy makes "delete the app-data files" insufficient to
    /// reset the trial: the record also lives with the data.
    /// </summary>
    public static class TrialDbStore
    {
        public static async Task<string?> ReadAsync(CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(AppState.CurrentCompanyCode))
                return null;
            try
            {
                var cs = DatabaseRuntime.GetConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                    return null;
                await using var connection = Open(cs);
                await connection.OpenAsync(ct).ConfigureAwait(false);
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT envelope FROM trial_state WHERE id = 1";
                var value = await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
                return value as string;
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException)
            {
                // Pre-migration database or unbound context: the
                // file copies carry the trial; the DB copy joins
                // once the schema lands. Not an error state.
                return null;
            }
            catch (Exception ex)
            {
                AppHost.Errors.Report(ErrorCodes.LicenseCheckFailed, ex, "Trial.DbRead");
                return null;
            }
        }

        public static async Task WriteAsync(string envelopeJson, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(AppState.CurrentCompanyCode))
                return;
            try
            {
                var cs = DatabaseRuntime.GetConnectionString();
                if (string.IsNullOrWhiteSpace(cs))
                    return;
                await using var connection = Open(cs);
                await connection.OpenAsync(ct).ConfigureAwait(false);
                await using var command = connection.CreateCommand();
                command.CommandText = DatabaseRuntime.IsPostgreSql()
                    ? "INSERT INTO trial_state (id, envelope, updated_at) VALUES (1, @env, @now) " +
                      "ON CONFLICT (id) DO UPDATE SET envelope = EXCLUDED.envelope, updated_at = EXCLUDED.updated_at"
                    : "INSERT INTO trial_state (id, envelope, updated_at) VALUES (1, @env, @now) " +
                      "ON CONFLICT(id) DO UPDATE SET envelope = excluded.envelope, updated_at = excluded.updated_at";
                var env = command.CreateParameter();
                env.ParameterName = "@env";
                env.Value = envelopeJson;
                command.Parameters.Add(env);
                var now = command.CreateParameter();
                now.ParameterName = "@now";
                now.Value = DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
                command.Parameters.Add(now);
                await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException)
            {
                // Same pre-migration tolerance as the read path.
            }
            catch (Exception ex)
            {
                AppHost.Errors.Report(ErrorCodes.LicenseCheckFailed, ex, "Trial.DbWrite");
            }
        }

        private static DbConnection Open(string connectionString)
            => DatabaseRuntime.IsPostgreSql()
                ? new NpgsqlConnection(connectionString)
                : new SqliteConnection(DatabaseRuntime.NormalizeSqliteConnectionString(connectionString));
    }

    /// <summary>
    /// The trial as an entitlement source. Grants full features
    /// (all modules, writable) while the signed record is inside
    /// its 15 days; afterwards yields the expired snapshot that
    /// drives the view-only demo state and the login expired
    /// screen. A real license always outranks it (chain order), so
    /// activation revives the same data untouched.
    /// </summary>
    public sealed class TrialProvider : IEntitlementProvider
    {
        private readonly TrialStore _store;
        private readonly ILogServ _log;
        private readonly Func<Task<string?>> _readDb;
        private readonly Func<string, Task> _writeDb;

        public TrialProvider(
            TrialStore store,
            ILogServ log,
            Func<Task<string?>>? readDb = null,
            Func<string, Task>? writeDb = null)
        {
            _store = store;
            _log = log;
            _readDb = readDb ?? (() => TrialDbStore.ReadAsync());
            _writeDb = writeDb ?? (json => TrialDbStore.WriteAsync(json));
        }

        public string Name => "Trial";

        public async Task<EntitlementSnapshot?> TryLoadAsync(CancellationToken ct = default)
        {
            var dbCopy = await _readDb().ConfigureAwait(false);
            var evaluation = _store.Evaluate(dbCopy, createIfMissing: false);

            var envelope = _store.CurrentEnvelopeJson();
            if (!string.IsNullOrWhiteSpace(envelope))
                await _writeDb(envelope).ConfigureAwait(false);

            _log.LogInfo("Entitlements",
                $"Trial provider: state={evaluation.State} daysRemaining={evaluation.DaysRemaining} code={evaluation.FailureCode ?? "-"}.");

            if (evaluation.State == TrialState.NotStarted)
                return null;

            return evaluation.State switch
            {
                TrialState.Active => new EntitlementSnapshot
                {
                    Status = EntitlementStatus.Valid,
                    Edition = "Trial",
                    IsTrial = true,
                    Modules = DevModeProvider.AllModules,
                    LicenseId = $"TRIAL-{evaluation.Payload!.TrialId[..8]}",
                    CustomerName = "Trial",
                    ExpiresAt = evaluation.Payload.ExpiresUtc,
                    Source = EntitlementSource.Trial,
                    ValidatedAtUtc = evaluation.EffectiveNowUtc
                },
                TrialState.Expired => new EntitlementSnapshot
                {
                    Status = EntitlementStatus.Expired,
                    Edition = "Trial",
                    IsTrial = true,
                    LicenseId = evaluation.Payload is null ? null : $"TRIAL-{evaluation.Payload.TrialId[..8]}",
                    ExpiresAt = evaluation.Payload?.ExpiresUtc,
                    Source = EntitlementSource.Trial,
                    FailureCode = ErrorCodes.TrialExpired,
                    ValidatedAtUtc = evaluation.EffectiveNowUtc
                },
                TrialState.ForeignDevice => new EntitlementSnapshot
                {
                    Status = EntitlementStatus.BindingMismatch,
                    Edition = "Trial",
                    IsTrial = true,
                    Source = EntitlementSource.Trial,
                    FailureCode = ErrorCodes.LicenseBindingMismatch,
                    ValidatedAtUtc = evaluation.EffectiveNowUtc
                },
                _ => new EntitlementSnapshot
                {
                    Status = EntitlementStatus.SignatureInvalid,
                    Edition = "Trial",
                    IsTrial = true,
                    Source = EntitlementSource.Trial,
                    FailureCode = ErrorCodes.TrialTampered,
                    ValidatedAtUtc = evaluation.EffectiveNowUtc
                }
            };
        }
    }
}
