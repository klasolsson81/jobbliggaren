using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// #197 — the two files that are the offsite backup target's configuration,
/// <c>deploy/backup/scaleway-lifecycle.json</c> and <c>deploy/backup/scaleway-bucket-policy.json</c>.
///
/// <para>
/// <b>Nothing reads these files at runtime.</b> The owner applies them to the bucket by hand, so a
/// property one of them loses fails nowhere until the bucket shows it, and the properties worth
/// holding are the ones a bucket does not show. A prefix the box may write with no noncurrent rule
/// keeps every overwritten version indefinitely, every replaced DEK generation included. A box
/// statement that loses its address condition makes a copy of the box's key usable from anywhere.
/// Neither produces an error, and both read as the file working.
/// </para>
///
/// <para>
/// <b>The two files are checked together because one rule spans both.</b> The prefixes the box may
/// write are derived from the policy's <c>Resource</c>, never from a <c>Sid</c> or from a list kept
/// here, so a prefix added to the box's grant arrives with its demand for a lifecycle rule pair
/// (#2359's <c>hostlogs/</c> is the first that will).
/// </para>
///
/// <para>
/// <b>The predicate returns violations instead of asserting, so that every rule is shown to
/// fire.</b> One case runs it over the tracked files. Each theory case mutates one property of an
/// in-memory copy and asserts that its own code is reported. A rule that no case can trip may
/// already be checking nothing.
/// </para>
/// </summary>
public class BackupTargetConfigPinTests
{
    private const string LifecycleFile = "deploy/backup/scaleway-lifecycle.json";
    private const string PolicyFile = "deploy/backup/scaleway-bucket-policy.json";
    private const string Bucket = "jobbliggaren-backups";
    private const string BoxPrincipal = "application_id:";
    private const string OwnerPrincipal = "user_id:";
    private const string MainPrefix = "main/";
    private const string DeksPrefix = "deks/";

    private static readonly string[] RuleKeys =
        ["ID", "Status", "Filter", "Expiration", "NoncurrentVersionExpiration", "AbortIncompleteMultipartUpload"];

    private static readonly string[] PolicyKeys = ["Version", "Id", "Statement"];

    private static readonly string[] StatementKeys = ["Sid", "Effect", "Principal", "Action", "Resource", "Condition"];

    private static readonly string[] BoxActions = ["s3:PutObject", "s3:GetObject", "s3:ListBucket"];

    private static readonly string[] BoxConditionOperators = ["Bool", "IpAddress", "StringEquals"];

    [Fact]
    public void TheTrackedFiles_BreakNoRule()
    {
        var violations = Violations(Load(LifecycleFile), Load(PolicyFile));

        violations.ShouldBeEmpty(
            "the tracked bucket configuration breaks these rules:" + Environment.NewLine +
            string.Join(Environment.NewLine, violations));
    }

    [Theory]
    // Lifecycle
    [InlineData("lifecycle-not-a-rule-list", "L1")]
    [InlineData("main-gains-newer-noncurrent-versions", "L2")]
    [InlineData("main-gains-transitions", "L2")]
    [InlineData("main-filter-gains-a-tag", "L2")]
    [InlineData("main-noncurrent-days-zero", "L2")]
    [InlineData("marker-rule-also-carries-days", "L2")]
    [InlineData("deks-rule-disabled", "L3")]
    [InlineData("deks-reuses-the-main-id", "L4")]
    [InlineData("a-second-main-rule", "L5")]
    [InlineData("main-loses-noncurrent", "L6")]
    [InlineData("deks-loses-expiration", "L6")]
    [InlineData("box-gains-a-prefix-with-no-rule", "L6")]
    [InlineData("whole-bucket-rule-expires-current-versions", "L7")]
    [InlineData("whole-bucket-rule-expires-noncurrent-versions", "L7")]
    [InlineData("no-delete-marker-rule", "L8")]
    [InlineData("delete-marker-rule-scoped-to-a-prefix", "L8")]
    [InlineData("no-multipart-abort-rule", "L9")]
    [InlineData("deks-expire-with-main", "L10")]
    // Policy
    [InlineData("policy-version-changed", "P1")]
    [InlineData("owner-statement-denies", "P2")]
    [InlineData("box-statement-gains-not-action", "P3")]
    [InlineData("policy-gains-an-unknown-element", "P3")]
    [InlineData("owner-principal-wildcard", "P4")]
    [InlineData("box-gains-delete-object", "P5")]
    [InlineData("box-gains-get-object-version", "P5")]
    [InlineData("box-gains-every-action", "P5")]
    [InlineData("list-loses-its-prefix-condition", "P6")]
    [InlineData("list-prefix-widened-to-the-bucket", "P6")]
    [InlineData("list-statement-gains-an-object-action", "P6")]
    [InlineData("box-object-statement-loses-source-ip", "P7")]
    [InlineData("box-list-statement-loses-secure-transport", "P7")]
    [InlineData("box-statements-carry-different-addresses", "P7")]
    [InlineData("box-statement-gains-not-ip-address", "P7")]
    [InlineData("box-v6-widened-to-a-64", "P8")]
    [InlineData("box-v4-address-missing", "P8")]
    [InlineData("box-v6-address-not-canonical", "P8")]
    [InlineData("owner-statement-gains-a-condition", "P9")]
    [InlineData("box-writes-the-whole-bucket", "P10")]
    [InlineData("owner-resource-names-another-bucket", "P10")]
    [InlineData("box-action-in-an-unknown-form", "P11")]
    [InlineData("box-loses-its-deks-write", "P12")]
    public void EachRule_FiresOnItsOwnCounterfactual(string mutation, string expectedCode)
    {
        var lifecycle = Load(LifecycleFile);
        var policy = Load(PolicyFile);

        Mutate(mutation, lifecycle, policy);
        var violations = Violations(lifecycle, policy);

        violations.Any(violation => violation.StartsWith(expectedCode + " ", StringComparison.Ordinal))
            .ShouldBeTrue(
                $"mutation '{mutation}' should be reported as {expectedCode}, but the predicate " +
                $"reported [{string.Join("; ", violations)}]");
    }

    /// <summary>
    /// Every rule, in one place. Codes starting with <c>P</c> are the policy's, codes starting
    /// with <c>L</c> the lifecycle's; each message says why the property is held.
    /// </summary>
    private static List<string> Violations(JsonNode lifecycle, JsonNode policy)
    {
        var violations = new List<string>();
        var boxWritePrefixes = CheckPolicy(policy, violations);
        CheckLifecycle(lifecycle, boxWritePrefixes, violations);
        return violations;
    }

    private static HashSet<string> CheckPolicy(JsonNode policy, List<string> violations)
    {
        var boxWritePrefixes = new HashSet<string>(StringComparer.Ordinal);

        if (policy is not JsonObject root || root["Statement"] is not JsonArray statements || statements.Count == 0)
        {
            violations.Add("P1 the policy must be an object with a non-empty Statement array");
            return boxWritePrefixes;
        }

        if (Text(root["Version"]) != "2023-04-17")
        {
            violations.Add(
                "P1 Version must be 2023-04-17. The case that an address condition can only take " +
                "grants away, which is what lets a refusal measured without it stand with it, is " +
                "made for that grammar.");
        }

        foreach (var key in KeysOf(root).Where(key => !PolicyKeys.Contains(key)))
        {
            violations.Add($"P3 the policy carries '{key}', which is outside the allowlist");
        }

        var boxAddressSets = new List<string>();

        foreach (var node in statements)
        {
            if (node is not JsonObject statement)
            {
                violations.Add("P11 a statement is not an object");
                continue;
            }

            var sid = Text(statement["Sid"]) ?? "<no Sid>";

            foreach (var key in KeysOf(statement).Where(key => !StatementKeys.Contains(key)))
            {
                violations.Add(
                    $"P3 {sid}: '{key}' is outside the allowlist. A Not- element grants by exclusion, " +
                    "so one added to the box's statement widens it to everything it does not name.");
            }

            if (Text(statement["Effect"]) != "Allow")
            {
                violations.Add(
                    $"P2 {sid}: Effect must be Allow. The policy is read as a union of grants, and " +
                    "a statement of any other effect is one that reading does not cover.");
            }

            var principal = statement["Principal"] is JsonObject principalObject
                            && KeysOf(principalObject).SequenceEqual(["SCW"])
                ? Text(principalObject["SCW"])
                : null;
            var isBox = principal?.StartsWith(BoxPrincipal, StringComparison.Ordinal) == true;
            var isOwner = principal?.StartsWith(OwnerPrincipal, StringComparison.Ordinal) == true;

            if (!isBox && !isOwner)
            {
                violations.Add(
                    $"P4 {sid}: the principal must be one Scaleway '{BoxPrincipal}' (the box) or " +
                    $"'{OwnerPrincipal}' (the owner). Anything else grants this bucket to someone " +
                    "neither rule below speaks for.");
                continue;
            }

            var actions = StringsOf(statement["Action"], $"{sid} Action", violations);
            var resources = StringsOf(statement["Resource"], $"{sid} Resource", violations);
            if (actions is null || resources is null)
            {
                continue;
            }

            foreach (var resource in resources.Where(resource =>
                         resource != Bucket && !resource.StartsWith(Bucket + "/", StringComparison.Ordinal)))
            {
                violations.Add($"P10 {sid}: Resource '{resource}' is outside {Bucket}");
            }

            if (isOwner)
            {
                if (statement["Condition"] is not null)
                {
                    violations.Add(
                        $"P9 {sid}: the owner's statement carries no Condition. The owner is the " +
                        "only reader of a noncurrent version and the only one who can stop the " +
                        "lifecycle in an incident, so a condition here can lock the recovery path out.");
                }

                continue;
            }

            CheckBoxStatement(sid, statement, actions, resources, boxWritePrefixes, boxAddressSets, violations);
        }

        if (boxAddressSets.Distinct(StringComparer.Ordinal).Count() > 1)
        {
            violations.Add(
                "P7 the box's statements list different addresses. The box writes and lists from " +
                "the same host, so a difference means one of the two lists is wrong.");
        }

        if (!boxWritePrefixes.Contains(MainPrefix) || !boxWritePrefixes.Contains(DeksPrefix))
        {
            violations.Add(
                $"P12 the box must be able to write '{MainPrefix}' and '{DeksPrefix}', but its write " +
                $"prefixes are [{string.Join(", ", boxWritePrefixes.Order(StringComparer.Ordinal))}]. " +
                "A night that cannot write either half has no backup.");
        }

        return boxWritePrefixes;
    }

    private static void CheckBoxStatement(
        string sid,
        JsonObject statement,
        List<string> actions,
        List<string> resources,
        HashSet<string> boxWritePrefixes,
        List<string> boxAddressSets,
        List<string> violations)
    {
        foreach (var action in actions.Where(action => !BoxActions.Contains(action)))
        {
            violations.Add(
                $"P5 {sid}: the box is granted '{action}'. Its key is the one an attacker holds " +
                "after taking the box, so it may put, get and list and nothing more: no delete, no " +
                "version, lifecycle, policy, lock or ACL action.");
        }

        if (statement["Condition"] is not JsonObject condition)
        {
            violations.Add($"P7 {sid}: a box statement must carry a Condition");
            return;
        }

        foreach (var conditionOperator in KeysOf(condition).Where(key => !BoxConditionOperators.Contains(key)))
        {
            violations.Add(
                $"P7 {sid}: condition operator '{conditionOperator}' is outside the allowlist. " +
                "A negated operator grants by exclusion.");
        }

        if (!(condition["Bool"] is JsonObject boolCondition && Text(boolCondition["aws:SecureTransport"]) == "true"))
        {
            violations.Add($"P7 {sid}: the box's grants hold over TLS only (Bool aws:SecureTransport \"true\")");
        }

        var addresses = condition["IpAddress"] is JsonObject ipCondition
            ? StringsOf(ipCondition["aws:SourceIp"], $"{sid} aws:SourceIp", violations)
            : null;

        if (addresses is null || addresses.Count == 0)
        {
            violations.Add(
                $"P7 {sid}: the box's grants hold from the box's own addresses only " +
                "(IpAddress aws:SourceIp). Without it, a copy of the key works from anywhere.");
        }
        else
        {
            CheckAddresses(sid, addresses, violations);
            boxAddressSets.Add(string.Join(",", addresses.Order(StringComparer.Ordinal)));
        }

        if (actions.Contains("s3:ListBucket"))
        {
            var prefix = condition["StringEquals"] is JsonObject stringEquals ? Text(stringEquals["s3:prefix"]) : null;
            if (prefix != DeksPrefix)
            {
                violations.Add(
                    $"P6 {sid}: the box may list '{DeksPrefix}' only (StringEquals s3:prefix). The " +
                    $"'{MainPrefix}' names carry the run's timestamp, and a listing hands them to " +
                    "whoever holds the key.");
            }

            if (actions.Count != 1 || resources.Count != 1 || resources[0] != Bucket)
            {
                violations.Add(
                    $"P6 {sid}: s3:ListBucket sits alone, on the bucket itself, so its prefix " +
                    "condition is the only one in that statement.");
            }

            return;
        }

        foreach (var resource in resources)
        {
            var match = Regex.Match(resource, "^" + Regex.Escape(Bucket) + "/([a-z0-9-]+)/\\*$");
            if (!match.Success)
            {
                violations.Add(
                    $"P10 {sid}: a box object grant names one prefix, '{Bucket}/<prefix>/*', but " +
                    $"is '{resource}'. A grant over the whole bucket reaches prefixes no lifecycle " +
                    "rule covers.");
            }
            else if (actions.Contains("s3:PutObject"))
            {
                boxWritePrefixes.Add(match.Groups[1].Value + "/");
            }
        }
    }

    private static void CheckAddresses(string sid, List<string> addresses, List<string> violations)
    {
        var families = new HashSet<AddressFamily>();

        foreach (var entry in addresses)
        {
            if (!System.Net.IPNetwork.TryParse(entry, out var network))
            {
                violations.Add($"P8 {sid}: '{entry}' is not a CIDR");
                continue;
            }

            var family = network.BaseAddress.AddressFamily;
            var hostLength = family == AddressFamily.InterNetwork ? 32 : 128;

            if (network.PrefixLength != hostLength)
            {
                violations.Add(
                    $"P8 {sid}: '{entry}' is a /{network.PrefixLength}. Each entry is one host " +
                    "(/32 or /128): that a wider IPv6 prefix belongs to this box alone is not measured.");
            }

            if ($"{network.BaseAddress}/{network.PrefixLength}" != entry)
            {
                violations.Add(
                    $"P8 {sid}: '{entry}' is not in canonical form. The bucket's read-back is " +
                    "compared with this file as text.");
            }

            families.Add(family);
        }

        if (!families.Contains(AddressFamily.InterNetwork) || !families.Contains(AddressFamily.InterNetworkV6))
        {
            violations.Add(
                $"P8 {sid}: both address families are listed. The storage endpoint resolves to " +
                "both, and the box has a route in each.");
        }
    }

    private static void CheckLifecycle(JsonNode lifecycle, HashSet<string> boxWritePrefixes, List<string> violations)
    {
        if (lifecycle is not JsonObject root
            || !KeysOf(root).SequenceEqual(["Rules"])
            || root["Rules"] is not JsonArray rules
            || rules.Count == 0)
        {
            violations.Add("L1 the lifecycle must be exactly { \"Rules\": [ ... ] } with at least one rule");
            return;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var byPrefix = new Dictionary<string, ParsedRule>(StringComparer.Ordinal);
        var markerRules = 0;
        var abortRules = 0;

        foreach (var node in rules)
        {
            if (node is not JsonObject rule)
            {
                violations.Add("L1 a rule is not an object");
                continue;
            }

            var id = Text(rule["ID"]);
            var name = id ?? "<no ID>";
            if (string.IsNullOrEmpty(id) || !ids.Add(id))
            {
                violations.Add($"L4 rule ID '{name}' is missing or used twice");
            }

            foreach (var key in KeysOf(rule).Where(key => !RuleKeys.Contains(key)))
            {
                violations.Add(
                    $"L2 {name}: '{key}' is outside the allowlist. NewerNoncurrentVersions, " +
                    "Transitions and tag or size filters each change what a rule keeps, and none " +
                    "of them is part of the retention this file states.");
            }

            if (Text(rule["Status"]) != "Enabled")
            {
                violations.Add($"L3 {name}: Status must be Enabled");
            }

            var prefix = rule["Filter"] is JsonObject filter && KeysOf(filter).SequenceEqual(["Prefix"])
                ? Text(filter["Prefix"])
                : null;
            if (prefix is null)
            {
                violations.Add($"L2 {name}: Filter must be exactly {{ \"Prefix\": \"...\" }}");
                continue;
            }

            var parsed = ParseRule(name, rule, violations);

            if (prefix.Length == 0)
            {
                if (parsed.Days is not null || rule["NoncurrentVersionExpiration"] is not null)
                {
                    violations.Add(
                        $"L7 {name}: a whole-bucket rule carries only the multipart abort or the " +
                        "delete-marker cleanup. An expiry with no prefix reaches every prefix, " +
                        "including ones the box does not write.");
                }

                markerRules += parsed.RemovesDeleteMarkers ? 1 : 0;
                abortRules += parsed.AbortsMultipart ? 1 : 0;
                continue;
            }

            if (!byPrefix.TryAdd(prefix, parsed))
            {
                violations.Add($"L5 two rules filter on '{prefix}'; which one applies is not documented");
            }

            if (parsed.RemovesDeleteMarkers)
            {
                violations.Add($"L8 {name}: the delete-marker cleanup is one whole-bucket rule, not a prefix's");
            }
        }

        if (markerRules != 1)
        {
            violations.Add(
                "L8 exactly one whole-bucket rule carries Expiration { ExpiredObjectDeleteMarker: true }. " +
                "Without it every expired artefact leaves a marker behind.");
        }

        if (abortRules != 1)
        {
            violations.Add(
                "L9 exactly one whole-bucket rule aborts incomplete multipart uploads. A run " +
                "interrupted mid-upload otherwise leaves its parts stored, outside every other rule.");
        }

        foreach (var prefix in boxWritePrefixes.Order(StringComparer.Ordinal))
        {
            if (!byPrefix.TryGetValue(prefix, out var rule) || rule.Days is null || rule.NoncurrentDays is null)
            {
                violations.Add(
                    $"L6 {prefix}: the box may write here, so one rule filters on exactly '{prefix}' " +
                    "and carries both Expiration.Days and NoncurrentVersionExpiration.NoncurrentDays. " +
                    "Without the second, the bucket keeps every version the box overwrites.");
            }
        }

        if (byPrefix.TryGetValue(MainPrefix, out var main)
            && byPrefix.TryGetValue(DeksPrefix, out var deks)
            && main.Days is not null
            && deks.Days is not null
            && deks.Days <= main.Days)
        {
            violations.Add(
                $"L10 '{DeksPrefix}' expires after {deks.Days} days and '{MainPrefix}' after " +
                $"{main.Days}. The key copy must outlive the artefacts it opens, or a surviving " +
                "artefact has nothing to open it with (docs/runbooks/backup-restore.md §Retention).");
        }
    }

    private static ParsedRule ParseRule(string name, JsonObject rule, List<string> violations)
    {
        int? days = null;
        var removesDeleteMarkers = false;
        if (rule["Expiration"] is { } expiration)
        {
            if (expiration is JsonObject expirationObject && KeysOf(expirationObject).SequenceEqual(["Days"]))
            {
                days = PositiveInt(expirationObject["Days"]);
            }
            else if (expiration is JsonObject markerObject
                     && KeysOf(markerObject).SequenceEqual(["ExpiredObjectDeleteMarker"])
                     && markerObject["ExpiredObjectDeleteMarker"] is JsonValue markerValue
                     && markerValue.TryGetValue<bool>(out var removes)
                     && removes)
            {
                removesDeleteMarkers = true;
            }

            if (days is null && !removesDeleteMarkers)
            {
                violations.Add(
                    $"L2 {name}: Expiration is exactly {{ \"Days\": n > 0 }} or exactly " +
                    "{ \"ExpiredObjectDeleteMarker\": true }; the provider does not accept both in one rule.");
            }
        }

        int? noncurrentDays = null;
        if (rule["NoncurrentVersionExpiration"] is { } noncurrent)
        {
            noncurrentDays = noncurrent is JsonObject noncurrentObject
                             && KeysOf(noncurrentObject).SequenceEqual(["NoncurrentDays"])
                ? PositiveInt(noncurrentObject["NoncurrentDays"])
                : null;
            if (noncurrentDays is null)
            {
                violations.Add(
                    $"L2 {name}: NoncurrentVersionExpiration is exactly {{ \"NoncurrentDays\": n > 0 }}. " +
                    "NewerNoncurrentVersions can only keep versions longer than NoncurrentDays does.");
            }
        }

        var abortsMultipart = false;
        if (rule["AbortIncompleteMultipartUpload"] is { } abort)
        {
            abortsMultipart = abort is JsonObject abortObject
                              && KeysOf(abortObject).SequenceEqual(["DaysAfterInitiation"])
                              && PositiveInt(abortObject["DaysAfterInitiation"]) is not null;
            if (!abortsMultipart)
            {
                violations.Add($"L2 {name}: AbortIncompleteMultipartUpload is exactly {{ \"DaysAfterInitiation\": n > 0 }}");
            }
        }

        return new ParsedRule(days, noncurrentDays, removesDeleteMarkers, abortsMultipart);
    }

    private sealed record ParsedRule(int? Days, int? NoncurrentDays, bool RemovesDeleteMarkers, bool AbortsMultipart);

    private static void Mutate(string mutation, JsonNode lifecycle, JsonNode policy)
    {
        var rules = lifecycle["Rules"]!.AsArray();
        var statements = policy["Statement"]!.AsArray();

        switch (mutation)
        {
            case "lifecycle-not-a-rule-list":
                lifecycle.AsObject()["Rule"] = new JsonArray();
                break;
            case "main-gains-newer-noncurrent-versions":
                RuleFor(rules, MainPrefix)["NoncurrentVersionExpiration"]!.AsObject()["NewerNoncurrentVersions"] = 3;
                break;
            case "main-gains-transitions":
                RuleFor(rules, MainPrefix)["Transitions"] = new JsonArray();
                break;
            case "main-filter-gains-a-tag":
                RuleFor(rules, MainPrefix)["Filter"]!.AsObject()["Tag"] =
                    new JsonObject { ["Key"] = "keep", ["Value"] = "true" };
                break;
            case "main-noncurrent-days-zero":
                RuleFor(rules, MainPrefix)["NoncurrentVersionExpiration"]!.AsObject()["NoncurrentDays"] = 0;
                break;
            case "marker-rule-also-carries-days":
                MarkerRule(rules)["Expiration"]!.AsObject()["Days"] = 30;
                break;
            case "deks-rule-disabled":
                RuleFor(rules, DeksPrefix)["Status"] = "Disabled";
                break;
            case "deks-reuses-the-main-id":
                RuleFor(rules, DeksPrefix)["ID"] = (string)RuleFor(rules, MainPrefix)["ID"]!;
                break;
            case "a-second-main-rule":
                var second = RuleFor(rules, MainPrefix).DeepClone().AsObject();
                second["ID"] = "a-second-main-rule";
                rules.Add(second);
                break;
            case "main-loses-noncurrent":
                RuleFor(rules, MainPrefix).Remove("NoncurrentVersionExpiration");
                break;
            case "deks-loses-expiration":
                RuleFor(rules, DeksPrefix).Remove("Expiration");
                break;
            case "box-gains-a-prefix-with-no-rule":
                BoxStatementWith(statements, "s3:PutObject")["Resource"]!.AsArray().Add(Bucket + "/hostlogs/*");
                break;
            case "whole-bucket-rule-expires-current-versions":
                AbortRule(rules)["Expiration"] = new JsonObject { ["Days"] = 30 };
                break;
            case "whole-bucket-rule-expires-noncurrent-versions":
                AbortRule(rules)["NoncurrentVersionExpiration"] = new JsonObject { ["NoncurrentDays"] = 1 };
                break;
            case "no-delete-marker-rule":
                rules.Remove(MarkerRule(rules));
                break;
            case "delete-marker-rule-scoped-to-a-prefix":
                MarkerRule(rules)["Filter"]!.AsObject()["Prefix"] = "markers/";
                break;
            case "no-multipart-abort-rule":
                rules.Remove(AbortRule(rules));
                break;
            case "deks-expire-with-main":
                RuleFor(rules, DeksPrefix)["Expiration"]!.AsObject()["Days"] =
                    (int)RuleFor(rules, MainPrefix)["Expiration"]!["Days"]!;
                break;

            case "policy-version-changed":
                policy.AsObject()["Version"] = "2012-10-17";
                break;
            case "owner-statement-denies":
                OwnerStatement(statements)["Effect"] = "Deny";
                break;
            case "box-statement-gains-not-action":
                BoxStatementWith(statements, "s3:PutObject")["NotAction"] = "s3:DeleteObject";
                break;
            case "policy-gains-an-unknown-element":
                policy.AsObject()["Default"] = "Allow";
                break;
            case "owner-principal-wildcard":
                OwnerStatement(statements)["Principal"] = "*";
                break;
            case "box-gains-delete-object":
                BoxStatementWith(statements, "s3:PutObject")["Action"]!.AsArray().Add("s3:DeleteObject");
                break;
            case "box-gains-get-object-version":
                BoxStatementWith(statements, "s3:PutObject")["Action"]!.AsArray().Add("s3:GetObjectVersion");
                break;
            case "box-gains-every-action":
                BoxStatementWith(statements, "s3:ListBucket")["Action"] = "s3:*";
                break;
            case "list-loses-its-prefix-condition":
                BoxStatementWith(statements, "s3:ListBucket")["Condition"]!.AsObject().Remove("StringEquals");
                break;
            case "list-prefix-widened-to-the-bucket":
                BoxStatementWith(statements, "s3:ListBucket")["Condition"]!["StringEquals"]!.AsObject()["s3:prefix"] = "";
                break;
            case "list-statement-gains-an-object-action":
                BoxStatementWith(statements, "s3:ListBucket")["Action"] = new JsonArray("s3:ListBucket", "s3:GetObject");
                break;
            case "box-object-statement-loses-source-ip":
                BoxStatementWith(statements, "s3:PutObject")["Condition"]!.AsObject().Remove("IpAddress");
                break;
            case "box-list-statement-loses-secure-transport":
                BoxStatementWith(statements, "s3:ListBucket")["Condition"]!.AsObject().Remove("Bool");
                break;
            case "box-statements-carry-different-addresses":
                SourceIps(BoxStatementWith(statements, "s3:ListBucket")).Add("192.0.2.1/32");
                break;
            case "box-statement-gains-not-ip-address":
                BoxStatementWith(statements, "s3:PutObject")["Condition"]!.AsObject()["NotIpAddress"] =
                    new JsonObject { ["aws:SourceIp"] = "192.0.2.1/32" };
                break;
            case "box-v6-widened-to-a-64":
                ReplaceInEveryBoxStatement(statements, AddressFamily.InterNetworkV6, _ => "2001:db8::/64");
                break;
            case "box-v4-address-missing":
                ReplaceInEveryBoxStatement(statements, AddressFamily.InterNetwork, _ => null);
                break;
            case "box-v6-address-not-canonical":
                ReplaceInEveryBoxStatement(statements, AddressFamily.InterNetworkV6, entry => entry.ToUpperInvariant());
                break;
            case "owner-statement-gains-a-condition":
                OwnerStatement(statements)["Condition"] = new JsonObject
                {
                    ["Bool"] = new JsonObject { ["aws:SecureTransport"] = "true" },
                };
                break;
            case "box-writes-the-whole-bucket":
                BoxStatementWith(statements, "s3:PutObject")["Resource"] = Bucket + "/*";
                break;
            case "owner-resource-names-another-bucket":
                OwnerStatement(statements)["Resource"] = "another-bucket/*";
                break;
            case "box-action-in-an-unknown-form":
                BoxStatementWith(statements, "s3:PutObject")["Action"] = new JsonObject();
                break;
            case "box-loses-its-deks-write":
                var resources = BoxStatementWith(statements, "s3:PutObject")["Resource"]!.AsArray();
                resources.Remove(resources.Single(resource => (string)resource! == Bucket + "/deks/*"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mutation), mutation, "no such mutation");
        }
    }

    private static JsonObject RuleFor(JsonArray rules, string prefix) =>
        rules.Select(rule => rule!.AsObject())
            .Single(rule => Text(rule["Filter"]?["Prefix"]) == prefix);

    private static JsonObject MarkerRule(JsonArray rules) =>
        rules.Select(rule => rule!.AsObject())
            .Single(rule => rule["Expiration"] is JsonObject expiration
                            && expiration.ContainsKey("ExpiredObjectDeleteMarker"));

    private static JsonObject AbortRule(JsonArray rules) =>
        rules.Select(rule => rule!.AsObject())
            .Single(rule => rule.ContainsKey("AbortIncompleteMultipartUpload"));

    private static JsonObject OwnerStatement(JsonArray statements) =>
        statements.Select(statement => statement!.AsObject())
            .Single(statement => Text(statement["Principal"]?["SCW"])?.StartsWith(OwnerPrincipal, StringComparison.Ordinal) == true);

    private static JsonObject BoxStatementWith(JsonArray statements, string action) =>
        statements.Select(statement => statement!.AsObject())
            .Single(statement =>
                Text(statement["Principal"]?["SCW"])?.StartsWith(BoxPrincipal, StringComparison.Ordinal) == true
                && (statement["Action"] is JsonArray actions
                    ? actions.Any(candidate => Text(candidate) == action)
                    : Text(statement["Action"]) == action));

    private static JsonArray SourceIps(JsonObject statement) =>
        statement["Condition"]!["IpAddress"]!["aws:SourceIp"]!.AsArray();

    private static void ReplaceInEveryBoxStatement(
        JsonArray statements, AddressFamily family, Func<string, string?> replace)
    {
        foreach (var action in new[] { "s3:PutObject", "s3:ListBucket" })
        {
            var addresses = SourceIps(BoxStatementWith(statements, action));
            var entry = addresses.Single(address =>
                System.Net.IPNetwork.Parse((string)address!).BaseAddress.AddressFamily == family);
            var replacement = replace((string)entry!);
            var index = addresses.IndexOf(entry);
            addresses.RemoveAt(index);
            if (replacement is not null)
            {
                addresses.Insert(index, replacement);
            }
        }
    }

    private static List<string>? StringsOf(JsonNode? node, string where, List<string> violations)
    {
        if (Text(node) is { } single)
        {
            return [single];
        }

        if (node is JsonArray array && array.Count > 0 && array.All(item => Text(item) is not null))
        {
            return array.Select(item => Text(item)!).ToList();
        }

        violations.Add($"P11 {where} must be a string or a non-empty array of strings");
        return null;
    }

    private static IEnumerable<string> KeysOf(JsonObject node) => node.Select(property => property.Key);

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static int? PositiveInt(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out var number) && number > 0 ? number : null;

    private static JsonNode Load(string relativePath)
    {
        var path = Path.Combine(RepositoryRoot(), relativePath);
        File.Exists(path).ShouldBeTrue($"expected the tracked bucket configuration at {relativePath}");
        return JsonNode.Parse(File.ReadAllText(path))
               ?? throw new InvalidOperationException($"{relativePath} parsed to null");
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null
               && !(File.Exists(Path.Combine(dir.FullName, "Jobbliggaren.sln"))
                    && Directory.Exists(Path.Combine(dir.FullName, "src"))))
        {
            dir = dir.Parent;
        }

        dir.ShouldNotBeNull("could not locate the repository root from " + AppContext.BaseDirectory);
        return dir.FullName;
    }
}
