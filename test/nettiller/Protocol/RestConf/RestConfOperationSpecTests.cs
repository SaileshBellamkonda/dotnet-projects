// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;
using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of what each method states to the operation runner before anything is sent: its name, its access, its write intents and the planned text of a dry run. The methods follow RFC 8040 section 4 and RFC 8072 section 2.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfOperationSpecTests
{
	private const string PATH = "ietf-interfaces:interfaces";

	private const string REBOOT = "example-ops:reboot";

	private const int PLANNED_BOUND = 4096;

	private static readonly NameBasedPayloadRedactor _redactor = new(new PayloadRedactionOptions(), new SecretMasker([]));

	private delegate DeviceOperationSpec Builder(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists);

	private static DeviceOperationSpec Build(Builder builder, RestConfRequest request, RestConfOptions? options = null, IPayloadRedactor? redactor = null, RestConfSecretLists? lists = null) =>
		builder(request, options ?? new(), redactor ?? _redactor, lists ?? RestConfSecretLists.Empty);

	private static Builder Named(string method) => method switch
	{
		"get" => RestConfOperations.Get,
		"put" => RestConfOperations.Put,
		"patch" => RestConfOperations.Patch,
		"edits" => RestConfOperations.Edits,
		"post" => RestConfOperations.Post,
		"invoke" => RestConfOperations.Invoke,
		_ => RestConfOperations.Delete,
	};

	private static RestConfPayload Json(string content) => new() { Encoding = RestConfEncoding.Json, Content = content };

	private static RestConfEdit Edit(string id, RestConfEditOperation operation = RestConfEditOperation.Delete, RestConfPayload? value = null) =>
		new() { EditId = id, Operation = operation, Target = $"/interface={id}", Value = value };

	// A request that the method takes, with a body where it has one.
	private static RestConfRequest RequestFor(string method, string body = """{"ietf-interfaces:interfaces":{}}""") => method switch
	{
		"get" or "delete" => new() { Path = PATH },
		"edits" => new() { Path = PATH, Edits = [Edit("1", RestConfEditOperation.Merge, Json(body))] },
		"invoke" => new() { Path = REBOOT, Body = Json(body) },
		_ => new() { Path = PATH, Body = Json(body) },
	};

	private static void Refused(Builder builder, RestConfRequest request)
	{
		ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(() => Build(builder, request));
		Assert.DoesNotContain("canary", refusal.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the name, the access and the intent of each method that writes.
	/// </summary>
	/// <param name="method">The method.</param>
	/// <param name="name">The name of the operation.</param>
	/// <param name="intent">The text of its one intent.</param>
	[Theory]
	[InlineData("put", "restconf.put", "restconf put /data/ietf-interfaces:interfaces")]
	[InlineData("patch", "restconf.patch", "restconf patch /data/ietf-interfaces:interfaces")]
	[InlineData("edits", "restconf.edits", "restconf patch /data/ietf-interfaces:interfaces/interface=1")]
	[InlineData("post", "restconf.post", "restconf post /data/ietf-interfaces:interfaces")]
	[InlineData("invoke", "restconf.invoke", "restconf post /operations/example-ops:reboot")]
	[InlineData("delete", "restconf.delete", "restconf delete /data/ietf-interfaces:interfaces")]
	public void AWrite_StatesItsNameAccessAndIntent(string method, string name, string intent)
	{
		// Act
		DeviceOperationSpec spec = Build(Named(method), RequestFor(method));

		// Assert
		Assert.Equal(name, spec.Name);
		Assert.Equal(DeviceOperationAccess.Write, spec.Access);
		DeviceWriteIntent write = Assert.Single(spec.Writes);
		Assert.Equal(WriteKind.Operation, write.Kind);
		Assert.Equal(intent, write.Text);
		Assert.Null(write.Commit);
		Assert.Null(spec.Summary);
		Assert.Equal(1, spec.ItemCount);
		Assert.False(spec.DryRun);
		Assert.Null(spec.PlannedText);
	}

	/// <summary>
	/// Verifies that a read states its intent as its summary and writes nothing, also for the datastore and with a query, which is not part of the line.
	/// </summary>
	[Fact]
	public void ARead_StatesItsSummaryAndNoWrite()
	{
		// Act
		DeviceOperationSpec spec = Build(RestConfOperations.Get, new() { Path = PATH, Query = new() { Depth = 2, Fields = "canary" } });
		DeviceOperationSpec datastore = Build(RestConfOperations.Get, new());

		// Assert
		Assert.Equal("restconf.get", spec.Name);
		Assert.Equal(DeviceOperationAccess.Read, spec.Access);
		Assert.Equal("restconf get /data/ietf-interfaces:interfaces", spec.Summary);
		Assert.Empty(spec.Writes);
		Assert.Equal("restconf get /data", datastore.Summary);
	}

	/// <summary>
	/// Verifies that the writes that the datastore resource takes name it, and that the datastore cannot be deleted.
	/// </summary>
	[Fact]
	public void TheDatastore_IsNamedInAWrite_AndIsNotDeleted()
	{
		Assert.Equal("restconf put /data", Assert.Single(Build(RestConfOperations.Put, new()).Writes).Text);
		Assert.Equal("restconf post /data", Assert.Single(Build(RestConfOperations.Post, new()).Writes).Text);
		Refused(RestConfOperations.Delete, new());
	}

	/// <summary>
	/// Verifies that a path or a query that the method does not take is refused while the operation is described, before anything is connected.
	/// </summary>
	[Fact]
	public void ARequestThatTheMethodDoesNotTake_IsRefused()
	{
		Refused(RestConfOperations.Get, new() { Path = "a:b/../canary" });
		Refused(RestConfOperations.Put, new() { Path = "a:b?canary" });
		Refused(RestConfOperations.Delete, new() { Path = PATH, Query = new() { Depth = 1 } });
		Refused(RestConfOperations.Patch, new() { Path = PATH, Query = new() { Content = RestConfContent.All } });
		Refused(RestConfOperations.Get, new() { Path = PATH, Datastore = "canary" });
		Refused(RestConfOperations.Get, new() { Path = PATH, Encoding = (RestConfEncoding)7 });
	}

	/// <summary>
	/// Verifies that a YANG Patch states one intent for each edit, in order, up to the 64 that an operation can state.
	/// </summary>
	[Fact]
	public void Edits_StateOneIntentEach_UpTo64()
	{
		// Arrange
		RestConfRequest request = new() { Path = PATH, Edits = [.. Enumerable.Range(1, 64).Select(static index => Edit($"e{index}"))] };

		// Act
		DeviceOperationSpec spec = Build(RestConfOperations.Edits, request);

		// Assert
		Assert.Equal(64, spec.ItemCount);
		Assert.Equal(Enumerable.Range(1, 64).Select(static index => $"restconf delete /data/{PATH}/interface=e{index}"), spec.Writes.Select(static write => write.Text));
		Assert.All(spec.Writes, static write => Assert.Equal(WriteKind.Operation, write.Kind));
	}

	/// <summary>
	/// Verifies that a patch without an edit, with more than 64 or with one that is missing or has a bad target is refused.
	/// </summary>
	[Fact]
	public void Edits_OutsideTheirBounds_AreRefused()
	{
		Refused(RestConfOperations.Edits, new() { Path = PATH });
		Refused(RestConfOperations.Edits, new() { Path = PATH, Edits = [.. Enumerable.Range(1, 65).Select(static index => Edit($"e{index}"))] });
		Refused(RestConfOperations.Edits, new() { Path = PATH, Edits = [null!] });
		Refused(RestConfOperations.Edits, new() { Path = PATH, Edits = [Edit("1") with { Target = "canary" }] });
	}

	/// <summary>
	/// Verifies that an invocation is a write unless the caller declares it read-only and the options allow that operation; then it is judged as a read, on its summary.
	/// </summary>
	/// <param name="hint">What the caller declares.</param>
	/// <param name="allowed">The operation that the options name.</param>
	/// <param name="access">The access of the operation.</param>
	[Theory]
	[InlineData(null, null, DeviceOperationAccess.Write)]
	[InlineData(null, REBOOT, DeviceOperationAccess.Write)]
	[InlineData(DeviceOperationAccess.Read, null, DeviceOperationAccess.Write)]
	[InlineData(DeviceOperationAccess.Read, "example-ops:ping", DeviceOperationAccess.Write)]
	[InlineData(DeviceOperationAccess.Read, "example-ops:Reboot", DeviceOperationAccess.Write)]
	[InlineData(DeviceOperationAccess.Control, REBOOT, DeviceOperationAccess.Write)]
	[InlineData(DeviceOperationAccess.Read, REBOOT, DeviceOperationAccess.Read)]
	public void AnInvocation_IsAWrite_UnlessItIsDeclaredAndAllowedAsARead(DeviceOperationAccess? hint, string? allowed, DeviceOperationAccess access)
	{
		// Arrange
		RestConfOptions options = new();
		if (allowed is not null)
		{
			options.ReadOnlyOperations.Add(allowed);
		}

		// Act
		DeviceOperationSpec spec = Build(RestConfOperations.Invoke, new() { Path = REBOOT, AccessHint = hint }, options);

		// Assert
		Assert.Equal(access, spec.Access);
		if (access == DeviceOperationAccess.Read)
		{
			Assert.Equal("restconf post /operations/example-ops:reboot", spec.Summary);
			Assert.Empty(spec.Writes);
		}
		else
		{
			Assert.Null(spec.Summary);
			Assert.Equal("restconf post /operations/example-ops:reboot", Assert.Single(spec.Writes).Text);
		}
	}

	/// <summary>
	/// Verifies that the declaration of a read changes no other method: a delete stays a write.
	/// </summary>
	[Fact]
	public void TheAccessHint_DoesNotMakeAnotherMethodARead()
	{
		// Arrange
		RestConfOptions options = new();
		options.ReadOnlyOperations.Add(REBOOT);

		// Act
		DeviceOperationSpec spec = Build(RestConfOperations.Delete, new() { Path = REBOOT, AccessHint = DeviceOperationAccess.Read }, options);

		// Assert
		Assert.Equal(DeviceOperationAccess.Write, spec.Access);
	}

	/// <summary>
	/// Verifies that an invocation takes an operation name only, without a datastore or a query (RFC 8040 section 3.6).
	/// </summary>
	[Fact]
	public void AnInvocationOfSomethingElse_IsRefused()
	{
		Refused(RestConfOperations.Invoke, new());
		Refused(RestConfOperations.Invoke, new() { Path = "a:canary/b" });
		Refused(RestConfOperations.Invoke, new() { Path = REBOOT, Datastore = "ietf-datastores:running" });
		Refused(RestConfOperations.Invoke, new() { Path = REBOOT, Query = new() { Insert = RestConfInsertPosition.First } });
		Assert.Single(Build(RestConfOperations.Invoke, new() { Path = REBOOT, Query = new() }).Writes);
	}

	/// <summary>
	/// Verifies that a dry run plans the method, the path, the encoding and the body with the listed names masked, and that neither the intent nor the plan holds the masked value.
	/// </summary>
	/// <param name="method">The method.</param>
	/// <param name="line">The first line of the plan.</param>
	[Theory]
	[InlineData("put", "PUT /data/ietf-interfaces:interfaces")]
	[InlineData("patch", "PATCH /data/ietf-interfaces:interfaces")]
	[InlineData("edits", "PATCH /data/ietf-interfaces:interfaces")]
	[InlineData("post", "POST /data/ietf-interfaces:interfaces")]
	[InlineData("invoke", "POST /operations/example-ops:reboot")]
	public void ADryRun_PlansTheRequestWithTheBodyRedacted(string method, string line)
	{
		// Act
		DeviceOperationSpec spec = Build(Named(method), RequestFor(method, """{"a:b":{"password":"canary-secret","mtu":1500}}""") with { DryRun = true });

		// Assert
		Assert.True(spec.DryRun);
		string planned = spec.PlannedText!;
		Assert.StartsWith($"{line}\nencoding: json\n", planned, StringComparison.Ordinal);
		Assert.Contains("\"mtu\":1500", planned, StringComparison.Ordinal);
		Assert.Contains($"\"password\":\"{SecretMasker.MASK}\"", planned, StringComparison.Ordinal);
		Assert.DoesNotContain("canary-secret", planned, StringComparison.Ordinal);
		Assert.All(spec.Writes, static write => Assert.DoesNotContain("canary-secret", write.Text, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the plan of a request without a body, of one in XML and of the edits of a patch.
	/// </summary>
	[Fact]
	public void ADryRun_NamesTheEncodingAndEachEdit()
	{
		// Arrange
		RestConfPayload xml = new() { Encoding = RestConfEncoding.Xml, Content = """<a xmlns="urn:a"><secret>canary</secret></a>""" };

		// Act
		string delete = Build(RestConfOperations.Delete, new() { Path = PATH, DryRun = true }).PlannedText!;
		string put = Build(RestConfOperations.Put, new() { Path = PATH, Body = xml, DryRun = true }).PlannedText!;
		string edits = Build(RestConfOperations.Edits, new() { Path = PATH, Edits = [Edit("1"), Edit("2", RestConfEditOperation.Create, xml)], DryRun = true }).PlannedText!;
		string read = Build(RestConfOperations.Get, new() { Path = PATH, Encoding = RestConfEncoding.Xml, DryRun = true }).PlannedText!;

		// Assert
		Assert.Equal($"DELETE /data/{PATH}\nencoding: json", delete);
		Assert.Equal($"PUT /data/{PATH}\nencoding: xml\n<a xmlns=\"urn:a\"><secret>{SecretMasker.MASK}</secret></a>", put);
		Assert.Equal(
			$"PATCH /data/{PATH}\nencoding: json\nedit 1: delete /interface=1\nedit 2: create /interface=2\n<a xmlns=\"urn:a\"><secret>{SecretMasker.MASK}</secret></a>",
			edits);
		Assert.Equal($"GET /data/{PATH}\nencoding: xml", read);
	}

	/// <summary>
	/// Verifies that a body that the redactor cannot read, or a redactor that fails, leaves the body out of the plan.
	/// </summary>
	[Fact]
	public void ADryRun_WithABodyThatCannotBeRedacted_PlansNoBody()
	{
		// Arrange
		RestConfRequest malformed = new() { Path = PATH, Body = Json("{canary"), DryRun = true };
		RestConfRequest sound = new() { Path = PATH, Body = Json("""{"a:b":"canary"}"""), DryRun = true };

		// Act
		string withheld = Build(RestConfOperations.Put, malformed).PlannedText!;
		string thrown = Build(RestConfOperations.Put, sound, redactor: new FailingRedactor()).PlannedText!;

		// Assert
		Assert.All(new[] { withheld, thrown }, static planned => Assert.Equal($"PUT /data/{PATH}\nencoding: json\n(body withheld)", planned));
	}

	/// <summary>
	/// Verifies that the planned text stays within the bound of the runner and is not cut inside a surrogate pair.
	/// </summary>
	/// <param name="padding">The characters in front of the pairs, to move the cut across one.</param>
	[Theory]
	[InlineData("")]
	[InlineData("x")]
	public void ADryRun_OfALongBody_IsBounded(string padding)
	{
		// Arrange
		string body = $"<a xmlns=\"urn:a\">{padding}{string.Concat(Enumerable.Repeat("\U0001F310", 4000))}</a>";

		// Act
		string planned = Build(RestConfOperations.Put, new() { Path = PATH, Body = new() { Encoding = RestConfEncoding.Xml, Content = body }, DryRun = true }).PlannedText!;

		// Assert
		Assert.InRange(planned.Length, PLANNED_BOUND - 1, PLANNED_BOUND);
		Assert.EndsWith("\n(truncated)", planned, StringComparison.Ordinal);
		Assert.False(char.IsHighSurrogate(planned[planned.Length - "\n(truncated)".Length - 1]));
	}

	/// <summary>
	/// Verifies over random bodies, with a fixed seed, that no intent of any method holds a value of the body.
	/// </summary>
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fixed seed makes the property test repeatable; nothing is a secret.")]
	public void NoIntent_HoldsAValueOfTheBody()
	{
		// Arrange
		Random random = new(20261220);
		string[] methods = ["put", "patch", "edits", "post", "invoke"];
		string Value() => $"v{random.NextInt64():x}{random.NextInt64():x}";

		for (int run = 0; run < 200; run++)
		{
			string method = methods[run % methods.Length];
			string[] values = [Value(), Value(), Value()];
			string body = $$$"""{"a:{{{values[0]}}}":{"name":"{{{values[1]}}}","password":"{{{values[2]}}}"}}""";

			// Act
			DeviceOperationSpec spec = Build(Named(method), RequestFor(method, body) with { DryRun = run % 2 == 0, Comment = values[1], PatchId = values[0] });

			// Assert
			Assert.All(spec.Writes, write => Assert.All(values, value => Assert.DoesNotContain(value, write.Text, StringComparison.Ordinal)));
		}
	}

	/// <summary>
	/// Verifies that the runner takes what every method states: a dry run returns the plan and a call runs the work.
	/// </summary>
	/// <param name="method">The method.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("get")]
	[InlineData("put")]
	[InlineData("patch")]
	[InlineData("edits")]
	[InlineData("post")]
	[InlineData("invoke")]
	[InlineData("delete")]
	public async Task TheRunner_TakesWhatEachMethodStates(string method)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseRestConfProtocol();
		await using ServiceProvider provider = services.BuildServiceProvider();
		IDeviceOperationRunner runner = provider.GetRequiredService<IDeviceOperationRunner>();
		DeviceEndpointRequest endpoint = new()
		{
			Target = new DeviceTarget("device.invalid", Credentials: new DeviceCredentials("operator", "canary-password-1")),
			Descriptor = RestConfDescriptor.Instance,
			Connect = static (_, _) => ValueTask.FromResult(new DeviceEndpointConnection(new MemoryStream(), new DeviceEndpointInfo())),
		};

		foreach (bool dryRun in new[] { true, false })
		{
			DeviceOperationSpec spec = Build(Named(method), RequestFor(method) with { DryRun = dryRun });

			// Act
			DeviceOperationOutcome<bool> outcome = await runner.RunAsync(endpoint, spec, static (_, _) => ValueTask.FromResult(true), TestContext.Current.CancellationToken);

			// Assert
			Assert.Equal(!dryRun, outcome.Executed);
			Assert.Equal(spec.PlannedText, outcome.PlannedText);
		}
	}

	/// <summary>
	/// Verifies that the plan of a dry run names where an entry goes, which the intent does not.
	/// </summary>
	[Fact]
	public void ThePlan_NamesInsertAndPoint()
	{
		RestConfRequest request = new()
		{
			Path = PATH,
			Body = Json("""{"a:b":1}"""),
			Query = new() { Insert = RestConfInsertPosition.After, Point = "/a:b=1" },
			DryRun = true,
		};
		RestConfRequest patch = new()
		{
			Path = PATH,
			Edits = [new() { EditId = "1", Operation = RestConfEditOperation.Move, Target = "/x=2", Where = RestConfInsertPosition.Before, Point = "/x=1" }],
			DryRun = true,
		};

		DeviceOperationSpec put = Build(RestConfOperations.Put, request);

		Assert.Contains("\ninsert: after\npoint: /a:b=1\n", put.PlannedText, StringComparison.Ordinal);
		Assert.DoesNotContain("after", Assert.Single(put.Writes).Text, StringComparison.Ordinal);
		Assert.Contains("edit 1: move /x=2 where before point /x=1", Build(RestConfOperations.Edits, patch).PlannedText, StringComparison.Ordinal);
	}

	private sealed class FailingRedactor : IPayloadRedactor
	{
		public OperationPayload Redact(OperationPayload payload, PayloadRedactionContext context) => throw new InvalidOperationException("canary");
	}
}
