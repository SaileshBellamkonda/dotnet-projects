// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The structured document code: typed values of a record on their way to the JSON document of the parser chain, the comparison of two documents in both of its forms (the list of changes and the JSON Patch), and
/// the snapshot of a document with its plain and its keyed hash.
/// </summary>
internal static class StructuredStep
{
	private const string OLD_STATE = """{"hostname":"lab-r1","uptime":"5d","counters":{"in":18446744073709551615,"out":1.0},"interfaces":[{"name":"Gi0/0","mtu":1500,"up":true},{"name":"Gi0/1","mtu":1500,"up":false}],"motd":"caf\u00e9"}""";

	private const string NEW_STATE = """{"hostname":"lab-r1","uptime":"6d","counters":{"in":18446744073709551615,"out":1},"interfaces":[{"name":"Gi0/1","mtu":9000,"up":false},{"name":"Gi0/0","mtu":1500,"up":true},{"name":"Gi0/2","mtu":1500,"up":false}],"motd":"caf\u00e9","ntp":"192.0.2.10"}""";

	// The old state with its members and rows in another order, another uptime and the counter written as 1.0 and 1: equal to OLD_STATE under the options of KeyedOptions.
	private const string REORDERED_STATE = """{"motd":"caf\u00e9","interfaces":[{"up":false,"mtu":1500,"name":"Gi0/1"},{"up":true,"name":"Gi0/0","mtu":1500}],"counters":{"out":1,"in":18446744073709551615},"uptime":"9d","hostname":"lab-r1"}""";

	private static readonly byte[] _hashKey = Encoding.ASCII.GetBytes("smoke-structured-key-0123456789");

	private static readonly byte[] _otherKey = Encoding.ASCII.GetBytes("smoke-other-key-0123456789");

	// The uptime is left out and the rows of the interfaces are paired by their name.
	private static readonly StructuredDiffOptions _keyedOptions = new()
	{
		ExcludeKeys = ["uptime"],
		KeyPaths = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["/interfaces"] = ["/name"] },
	};

	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("structured");
		RunTypedDocuments(host, cancellationToken);
		RunComparisons();
		RunSnapshots();
		return Task.CompletedTask;
	}

	private static void RunTypedDocuments(SmokeHost host, CancellationToken cancellationToken)
	{
		// The chain of the domain ssh holds the adapter of a CLI parser that declares types, the way a host that brings its own template engine would have it. No device connects through that domain, and the domain lab keeps the parser of the default domain, which the parsers step shows.
		StructuredOutputParserChain chain = host.Provider.GetRequiredKeyedService<StructuredOutputParserChain>(SmokeHost.SSH_KEY);

		StructuredParseOutcome typed = chain.TryParse("cisco_ios", TypedTableCliParser.TYPED_COMMAND, "Gi0/0 up 1500", cancellationToken: cancellationToken);
		SmokeOutput.Fact("typed table", typed.Status + " " + (typed.Node?.ToJsonString() ?? "(none)"));
		JsonArray? table = typed.Node as JsonArray;
		JsonNode? first = table is { Count: 2 } ? table[0] : null;
		JsonNode? second = table is { Count: 2 } ? table[1] : null;
		SmokeOutput.Check(
			"a typed column is a number, a flag or a text, and an untyped column stays a text",
			first?["mtu"]?.GetValueKind() == JsonValueKind.Number
				&& first["delta"]?.GetValueKind() == JsonValueKind.Number
				&& first["up"]?.GetValueKind() == JsonValueKind.True
				&& second?["up"]?.GetValueKind() == JsonValueKind.False
				&& first["ip"]?.GetValueKind() == JsonValueKind.String
				&& first["note"]?.GetValueKind() == JsonValueKind.String
				&& first["vlans"]?.GetValueKind() == JsonValueKind.Array);
		SmokeOutput.Check("an absent typed cell has no property", second is JsonObject cells && !cells.ContainsKey("mtu") && !cells.ContainsKey("ip") && cells.ContainsKey("note"));
		SmokeOutput.Check("a counter above 2^63 keeps every digit", string.Equals(first?["crc"]?.ToJsonString(), "18446744073709551615", StringComparison.Ordinal));

		StructuredParseOutcome plain = chain.TryParse("cisco_ios", TypedTableCliParser.PLAIN_COMMAND, "Gi0/2 1500", cancellationToken: cancellationToken);
		SmokeOutput.Fact("plain table", plain.Status + " " + (plain.Node?.ToJsonString() ?? "(none)"));
		SmokeOutput.Check("a record without typed values gives texts only", plain.Node is JsonArray { Count: 1 } && string.Equals(plain.Node.ToJsonString(), """[{"name":"Gi0/2","mtu":"1500"}]""", StringComparison.Ordinal));

		// The typed document goes through the comparison like any other: the rows are paired by their name, so the changed cell is found at its place.
		JsonNode? edited = typed.Node?.DeepClone();
		if (edited is JsonArray { Count: > 0 } editedRows && editedRows[0] is JsonObject editedRow)
		{
			editedRow["mtu"] = 9000;
		}

		StructuredDiffOptions rowsByName = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { [string.Empty] = ["/name"] } };
		WriteDiff("typed diff", StructuredDiff.Compare(typed.Node, edited, rowsByName));
	}

	private static void RunComparisons()
	{
		JsonNode? oldState = JsonNode.Parse(OLD_STATE);
		JsonNode? newState = JsonNode.Parse(NEW_STATE);

		StructuredDiffResult keyed = StructuredDiff.Compare(oldState, newState, _keyedOptions);
		WriteDiff("keyed diff", keyed);
		SmokeOutput.Check("the patch has one operation for each change", keyed.ToJsonPatch().Count == keyed.Changes.Count);
		SmokeOutput.Check("a keyed row that moved is no change", keyed.Changes.All(static change => !string.Equals(change.RowKey, "/name=\"Gi0/0\"", StringComparison.Ordinal)));

		StructuredDiffResult positional = StructuredDiff.Compare(oldState, newState, new StructuredDiffOptions { ExcludeKeys = ["uptime"] });
		SmokeOutput.Fact("positional diff", "added " + SmokeOutput.Number(positional.AddedCount) + ", removed " + SmokeOutput.Number(positional.RemovedCount) + ", changed " + SmokeOutput.Number(positional.ChangedCount));

		SmokeOutput.Check("the same documents in another order are equal under the keyed options", StructuredDiff.Compare(oldState, JsonNode.Parse(REORDERED_STATE), _keyedOptions).AreEqual);
		SmokeOutput.Check("1.0 and 1 are one number", StructuredDiff.Compare(JsonNode.Parse("""{"n":1.0}"""), JsonNode.Parse("""{"n":1}""")).AreEqual);
		SmokeOutput.Check("a counter above 2^53 is not rounded", StructuredDiff.Compare(JsonNode.Parse("""{"n":18446744073709551615}"""), JsonNode.Parse("""{"n":18446744073709551614}""")).ChangedCount == 1);
		SmokeOutput.Check(
			"an excluded path hides what it names",
			StructuredDiff.Compare(JsonNode.Parse("""{"counters":{"in":1,"out":2}}"""), JsonNode.Parse("""{"counters":{"in":5,"out":6}}"""), new StructuredDiffOptions { ExcludePaths = ["/counters/*"] }).AreEqual);

		JsonNode? servers = JsonNode.Parse("""{"ntp":["a","b","c"]}""");
		JsonNode? shuffled = JsonNode.Parse("""{"ntp":["c","a","b"]}""");
		SmokeOutput.Fact("unordered list equal", SmokeOutput.YesNo(StructuredDiff.Compare(servers, shuffled, new StructuredDiffOptions { ListMode = StructuredListMode.Unordered }).AreEqual));
		SmokeOutput.Fact("positional list changed", SmokeOutput.Number(StructuredDiff.Compare(servers, shuffled).ChangedCount));

		StructuredDiffResult truncated = StructuredDiff.Compare(oldState, newState, _keyedOptions with { MaxChanges = 1 });
		SmokeOutput.Fact("truncated diff", "changes " + SmokeOutput.Number(truncated.Changes.Count) + ", truncated " + SmokeOutput.YesNo(truncated.IsTruncated) + ", equal " + SmokeOutput.YesNo(truncated.AreEqual));
		SmokeOutput.Fact("truncated patch refused", PatchRefusal(truncated));
	}

	private static void RunSnapshots()
	{
		JsonNode? oldState = JsonNode.Parse(OLD_STATE);
		JsonNode? newState = JsonNode.Parse(NEW_STATE);
		JsonNode? reordered = JsonNode.Parse(REORDERED_STATE);

		StructuredSnapshot snapshot = StructuredSnapshot.Create(oldState, _keyedOptions);
		SmokeOutput.Fact("snapshot version", SmokeOutput.Number(snapshot.Version));
		SmokeOutput.Fact("snapshot keyed", SmokeOutput.YesNo(snapshot.IsKeyedHash));
		SmokeOutput.Fact("snapshot canonical", snapshot.CanonicalJson);
		SmokeOutput.Fact("snapshot sha256", snapshot.Sha256);
		SmokeOutput.Check("the plain hash is the SHA-256 of the canonical text", string.Equals(snapshot.Sha256, ConfigHash.Compute(snapshot.CanonicalJson), StringComparison.Ordinal));
		SmokeOutput.Check("the stored form compares equal to the document", StructuredDiff.Compare(snapshot.ToNode(), oldState, _keyedOptions).AreEqual);

		StructuredSnapshot same = StructuredSnapshot.Create(reordered, _keyedOptions);
		StructuredSnapshot other = StructuredSnapshot.Create(newState, _keyedOptions);
		SmokeOutput.Check(
			"documents that compare equal have equal snapshots",
			StructuredDiff.Compare(oldState, reordered, _keyedOptions).AreEqual
				&& string.Equals(same.Sha256, snapshot.Sha256, StringComparison.Ordinal)
				&& string.Equals(same.CanonicalJson, snapshot.CanonicalJson, StringComparison.Ordinal));
		SmokeOutput.Check(
			"documents that differ have different snapshots",
			!StructuredDiff.Compare(oldState, newState, _keyedOptions).AreEqual && !string.Equals(other.Sha256, snapshot.Sha256, StringComparison.Ordinal));

		StructuredSnapshot keyed = StructuredSnapshot.CreateKeyed(oldState, _hashKey, _keyedOptions);
		SmokeOutput.Fact("keyed snapshot keyed", SmokeOutput.YesNo(keyed.IsKeyedHash));
		SmokeOutput.Fact("keyed snapshot sha256", keyed.Sha256);
		SmokeOutput.Check(
			"the keyed hash is the HMAC-SHA256 of the same canonical text",
			keyed.IsKeyedHash
				&& string.Equals(keyed.CanonicalJson, snapshot.CanonicalJson, StringComparison.Ordinal)
				&& !string.Equals(keyed.Sha256, snapshot.Sha256, StringComparison.Ordinal)
				&& string.Equals(keyed.Sha256, ConfigHash.ComputeKeyed(snapshot.CanonicalJson, _hashKey), StringComparison.Ordinal));
		SmokeOutput.Check(
			"the keyed hash is deterministic and depends on the key",
			string.Equals(keyed.Sha256, StructuredSnapshot.CreateKeyed(reordered, _hashKey, _keyedOptions).Sha256, StringComparison.Ordinal)
				&& !string.Equals(keyed.Sha256, StructuredSnapshot.CreateKeyed(oldState, _otherKey, _keyedOptions).Sha256, StringComparison.Ordinal));
		SmokeOutput.Fact("short key refused", ShortKeyRefusal(oldState));
	}

	/// <summary>Writes the counts, the changes and the patch of a comparison.</summary>
	/// <param name="name">The name of the comparison, the start of its lines.</param>
	/// <param name="result">The result of the comparison.</param>
	private static void WriteDiff(string name, StructuredDiffResult result)
	{
		SmokeOutput.Fact(name + " equal", SmokeOutput.YesNo(result.AreEqual));
		SmokeOutput.Fact(name + " added", SmokeOutput.Number(result.AddedCount));
		SmokeOutput.Fact(name + " removed", SmokeOutput.Number(result.RemovedCount));
		SmokeOutput.Fact(name + " changed", SmokeOutput.Number(result.ChangedCount));
		SmokeOutput.Fact(name + " truncated", SmokeOutput.YesNo(result.IsTruncated));
		foreach (StructuredChange change in result.Changes)
		{
			SmokeOutput.Line("  " + change.Kind + " " + (change.OldPath ?? "-") + " > " + (change.NewPath ?? "-") + " [" + (change.RowKey ?? "-") + "] " + (change.OldValue?.ToJsonString() ?? "-") + " > " + (change.NewValue?.ToJsonString() ?? "-"));
		}

		SmokeOutput.Fact(name + " patch", result.ToJsonPatch().ToJsonString());
	}

	private static string PatchRefusal(StructuredDiffResult truncated)
	{
		try
		{
			return truncated.ToJsonPatch().ToJsonString();
		}
		catch (InvalidOperationException ex)
		{
			return ex.GetType().Name + ": " + ex.Message;
		}
	}

	private static string ShortKeyRefusal(JsonNode? document)
	{
		try
		{
			return StructuredSnapshot.CreateKeyed(document, Encoding.ASCII.GetBytes("short"), _keyedOptions).Sha256;
		}
		catch (ArgumentException ex)
		{
			return ex.GetType().Name + ": " + ex.Message;
		}
	}
}
