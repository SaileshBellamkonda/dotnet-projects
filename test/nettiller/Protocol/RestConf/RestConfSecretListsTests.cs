// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;
using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the masking of key values of secret lists. A list is secret when its name is in <c>PayloadRedaction:RedactedNames</c>, the way a leaf of that name is. The key values are masked in
/// the intent that policies, write gates and the audit read, in the plan of a dry run and in the texts that the device sends back. The request that is sent keeps the real values.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfSecretListsTests
{
	private const string HOST = "device.invalid";

	private const string KEY = "canary-key-7f3a";

	private const string SECRET_PATH = "ex:vault/secret=" + KEY;

	private const string MASK = "********";

	private static readonly RestConfSecretLists _lists = new(["secret", "private-key"]);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a node is a secret list when its local name is listed, compared as the redactor compares names: without a module, ignoring case, hyphens and underscores.
	/// </summary>
	/// <param name="name">The node.</param>
	/// <param name="secret">Whether it is a secret list.</param>
	[Theory]
	[InlineData("secret", true)]
	[InlineData("Secret", true)]
	[InlineData("ex:secret", true)]
	[InlineData("private_key", true)]
	[InlineData("privateKey", true)]
	[InlineData("ex:PrivateKey", true)]
	[InlineData("secrets", false)]
	[InlineData("name", false)]
	[InlineData("secret:name", false)]
	[InlineData("", false)]
	public void IsSecret_ComparesTheLocalNameLikeTheRedactor(string name, bool secret) => Assert.Equal(secret, _lists.IsSecret(name));

	/// <summary>
	/// Verifies that only the key values of a secret list are replaced, wherever the segment sits in the text and however its value is escaped, and that a query is left as it is.
	/// </summary>
	/// <param name="path">The text.</param>
	/// <param name="expected">The masked text.</param>
	[Theory]
	[InlineData("ex:vault/secret=abc", "ex:vault/secret=********")]
	[InlineData("ex:vault/secret=a%2Fb,c/inner=1", "ex:vault/secret=********/inner=1")]
	[InlineData("/secret=abc", "/secret=********")]
	[InlineData("/restconf/data/ex:vault/ex2:secret=abc/x=1", "/restconf/data/ex:vault/ex2:secret=********/x=1")]
	[InlineData("ex:vault/private-key=abc/secret=def", "ex:vault/private-key=********/secret=********")]
	[InlineData("ex:vault/user=abc", "ex:vault/user=abc")]
	[InlineData("ex:vault/secret", "ex:vault/secret")]
	[InlineData("ex:vault/secret=abc?depth=2", "ex:vault/secret=********?depth=2")]
	[InlineData("", "")]
	public void Mask_ReplacesTheKeysOfSecretLists(string path, string expected) => Assert.Equal(expected, _lists.Mask(path));

	/// <summary>
	/// Verifies that the values are found as the device would echo them, decoded, one for each key.
	/// </summary>
	[Fact]
	public void KeyValues_AreDecoded_AndKeepTheFormsThatADeviceOrABodyRepeats()
	{
		// A value with an escape is found as it is decoded, as the path wrote it and in the canonical escape, because a body or a device text repeats the one it likes.
		Assert.Equal(["a/b", "a%2Fb", "c", "def"], _lists.KeyValues("ex:vault/secret=a%2Fb,c/user=zz/private-key=def"));
		Assert.Equal(["a/b", "a%2fb", "a%2Fb"], _lists.KeyValues("ex:vault/secret=a%2fb"));
		Assert.Empty(_lists.KeyValues("ex:vault/user=zz"));
		Assert.Empty(RestConfSecretLists.Empty.KeyValues(SECRET_PATH));
		Assert.Equal(SECRET_PATH, RestConfSecretLists.Empty.Mask(SECRET_PATH));
	}

	/// <summary>
	/// Verifies that a location is masked as a path in its path, in the parameters of its query, whose values hold an escaped path, and in its fragment, and that the rest is kept.
	/// </summary>
	[Fact]
	public void ALocation_IsMaskedInItsPathItsQueryAndItsFragment()
	{
		Assert.Equal(
			"https://h.invalid/restconf/data/ex:vault/secret=********?point=%2Fex%3Avault%2Fsecret%3D********&depth=1#/ex:vault/secret=********",
			_lists.MaskUri("https://h.invalid/restconf/data/ex:vault/secret=ge-0%2F0?point=%2Fex%3Avault%2Fsecret%3Dge-0%252F0&depth=1#/ex:vault/secret=abc"));
		Assert.Equal("/restconf/data/ex:vault/user=abc?x=%2Fa%2Fuser%3Dabc", _lists.MaskUri("/restconf/data/ex:vault/user=abc?x=%2Fa%2Fuser%3Dabc"));
		Assert.Equal("ex:vault/secret=abc", RestConfSecretLists.Empty.MaskUri("ex:vault/secret=abc"));
	}

	/// <summary>
	/// Verifies that the intent of a call hides the key values of a secret list and keeps the rest of the line, so that a rule on the path matches the node and no longer its value.
	/// </summary>
	[Fact]
	public void TheIntent_HidesTheKeyValuesOfSecretLists()
	{
		Assert.Equal("restconf put /data/ex:vault/secret=********", RestConfIntentText.ForData(HttpMethod.Put, null, SECRET_PATH, _lists));
		Assert.Equal("restconf get /data/ex:vault/secret=********/note", RestConfIntentText.ForData(HttpMethod.Get, null, SECRET_PATH + "/note", _lists));
		Assert.Equal(
			"restconf patch /data/ex:vault/secret=********/user=zz",
			RestConfIntentText.ForEdit(RestConfEditOperation.Merge, null, SECRET_PATH, "/user=zz", _lists));
		Assert.Equal(
			"restconf delete /data/ex:vault/secret=********/secret=********",
			RestConfIntentText.ForEdit(RestConfEditOperation.Remove, null, "ex:vault", "/secret=a/secret=b", _lists));

		// Without lists the line is what it was.
		Assert.Equal($"restconf put /data/{SECRET_PATH}", RestConfIntentText.ForData(HttpMethod.Put, null, SECRET_PATH));
	}

	/// <summary>
	/// Verifies that the policy, the write gate and the audit hear no key value of a secret list, for a write and for a read, while the request that is sent holds the value (D47).
	/// </summary>
	/// <param name="write">Whether the call writes.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TheGovernance_HearsNoKeyValueOfASecretList(bool write)
	{
		await using RestConfContractHarness harness = Harness();
		DeviceTarget target = harness.Target(HOST);

		_ = write
			? await harness.Client.PutAsync(target, new() { Path = SECRET_PATH, Body = Entry("changed") }, Token)
			: await harness.Client.GetAsync(target, new() { Path = SECRET_PATH }, Token);

		string[] policy = [.. harness.Sinks.PolicyCalls.SelectMany(static call => call.Texts)];
		string[] gate = [.. harness.Sinks.GateCalls.SelectMany(static call => call.Writes).Select(static intent => intent.Text)];
		Assert.Contains(policy, text => text.EndsWith($"/data/ex:vault/secret={MASK}", StringComparison.Ordinal));
		Assert.Equal(write ? 1 : 0, gate.Length);
		Assert.All(gate, static text => Assert.EndsWith($"/data/ex:vault/secret={MASK}", text, StringComparison.Ordinal));
		Assert.NotEmpty(harness.Sinks.AuditEvents);

		string everywhere = string.Join('\n', [.. policy, .. gate, .. harness.Sinks.AuditEvents.Select(static audited => audited.ToString()), .. harness.Sinks.ApprovalCalls.Select(static call => call.ToString())]);
		Assert.DoesNotContain(KEY, everywhere, StringComparison.Ordinal);
		Assert.Contains($"/secret={KEY}", harness.Server.Received[^1].Address.AbsolutePath, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the edits of a YANG Patch are stated with their keys masked, that a list that is not secret keeps its keys, and that the patch that is sent names the value.
	/// </summary>
	[Fact]
	public async Task APatchOfEdits_StatesMaskedKeysForSecretLists()
	{
		await using RestConfContractHarness harness = Harness();
		RestConfRequest request = new()
		{
			Path = "ex:vault",
			Edits =
			[
				new() { EditId = "a", Operation = RestConfEditOperation.Delete, Target = $"/secret={KEY}" },
				new() { EditId = "b", Operation = RestConfEditOperation.Delete, Target = "/user=plain" },
			],
		};

		_ = await harness.Client.PatchEditsAsync(harness.Target(HOST), request, Token);

		WriteGateRequest asked = Assert.Single(harness.Sinks.GateCalls);
		Assert.Equal(["restconf delete /data/ex:vault/secret=********", "restconf delete /data/ex:vault/user=plain"], asked.Writes.Select(static write => write.Text));
		Assert.Contains(KEY, harness.Server.Received[^1].Body, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the plan of a dry run holds no key value of a secret list: not in the path, not in the point, not in an edit, and that nothing is sent.
	/// </summary>
	[Fact]
	public async Task TheDryRunPlan_HidesTheKeyValuesOfSecretLists()
	{
		await using RestConfContractHarness harness = Harness();
		DeviceTarget target = harness.Target(HOST);
		RestConfRequest edits = new()
		{
			Path = "ex:vault",
			DryRun = true,
			Edits = [new() { EditId = "a", Operation = RestConfEditOperation.Move, Target = $"/secret={KEY}", Where = RestConfInsertPosition.After, Point = $"/secret={KEY}x" }],
		};

		RestConfResponse put = await harness.Client.PutAsync(target, new() { Path = SECRET_PATH, Body = Entry("changed"), DryRun = true }, Token);
		RestConfResponse patched = await harness.Client.PatchEditsAsync(target, edits, Token);
		RestConfResponse pointed = await harness.Client.PostAsync(
			target, new() { Path = "ex:vault", Body = Entry("created"), Query = new() { Insert = RestConfInsertPosition.After, Point = SECRET_PATH }, DryRun = true }, Token);

		Assert.StartsWith($"PUT /data/ex:vault/secret={MASK}\n", put.PlannedText, StringComparison.Ordinal);
		Assert.Contains($"edit a: move /secret={MASK} where after point /secret={MASK}", patched.PlannedText, StringComparison.Ordinal);
		Assert.Contains($"point: ex:vault/secret={MASK}", pointed.PlannedText, StringComparison.Ordinal);
		Assert.All([put.PlannedText, patched.PlannedText, pointed.PlannedText], static plan => Assert.DoesNotContain(KEY, plan, StringComparison.Ordinal));
		Assert.Empty(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a device that repeats the key value in the path or the text of an error does not bring it back: the kept errors and the message hold the mask of the masker of the call in its place.
	/// </summary>
	[Fact]
	public async Task AnErrorThatEchoesAKeyValue_IsMasked()
	{
		await using RestConfContractHarness harness = Harness();
		JsonObject echo = new()
		{
			["ietf-restconf:errors"] = new JsonObject
			{
				["error"] = new JsonArray(new JsonObject
				{
					["error-type"] = "application",
					["error-tag"] = "invalid-value",
					["error-path"] = $"/ex:vault/secret[name='{KEY}']",
					["error-message"] = $"no such entry {KEY}",
				}),
			},
		};
		harness.Server.Faults.Add(RestConfFault.ErrorBody(400, echo.ToJsonString()));

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => harness.Client.GetAsync(harness.Target(HOST), new() { Path = SECRET_PATH }, Token));

		RestConfError error = Assert.Single(failure.GetRestConfErrors());
		Assert.Equal("/ex:vault/secret[name='***']", error.Path);
		Assert.Equal("no such entry ***", error.Message);
		Assert.DoesNotContain(KEY, failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device that repeats a key value that has an escape, in either form, does not bring it back.
	/// </summary>
	/// <param name="wire">The key as the path writes it.</param>
	/// <param name="decoded">The key as a device names it.</param>
	[Theory]
	[InlineData("ge-0%2F0", "ge-0/0")]
	[InlineData("bob%40corp", "bob@corp")]
	public async Task AnErrorThatEchoesAKeyWithAnEscape_IsMasked_InBothForms(string wire, string decoded)
	{
		await using RestConfContractHarness harness = Harness();
		JsonObject echo = new()
		{
			["ietf-restconf:errors"] = new JsonObject
			{
				["error"] = new JsonArray(new JsonObject
				{
					["error-type"] = "application",
					["error-tag"] = "invalid-value",
					["error-path"] = $"/ex:vault/secret[name='{decoded}']",
					["error-message"] = $"no entry secret={wire} named {decoded}",
				}),
			},
		};
		harness.Server.Faults.Add(RestConfFault.ErrorBody(400, echo.ToJsonString()));

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => harness.Client.GetAsync(harness.Target(HOST), new() { Path = $"ex:vault/secret={wire}" }, Token));

		RestConfError error = Assert.Single(failure.GetRestConfErrors());
		Assert.Equal("/ex:vault/secret[name='***']", error.Path);
		Assert.Equal("no entry secret=*** named ***", error.Message);
	}

	/// <summary>
	/// Verifies that a dry run holds no key value of a secret list that the body or an edit value repeats in a leaf that no name covers, in either form, for a key with an escape too.
	/// </summary>
	/// <param name="wire">The key as the path writes it.</param>
	/// <param name="decoded">The key as a body holds it.</param>
	[Theory]
	[InlineData(KEY, KEY)]
	[InlineData("ge-0%2F0", "ge-0/0")]
	[InlineData("bob%40corp", "bob@corp")]
	public async Task TheDryRunBodies_HideTheKeyValuesThatTheyRepeat(string wire, string decoded)
	{
		await using RestConfContractHarness harness = Harness();
		DeviceTarget target = harness.Target(HOST);
		RestConfPayload json = new() { Encoding = RestConfEncoding.Json, Content = $$"""{"ex:alias":"{{decoded}}","ex:ref":"/secret={{wire}}"}""" };
		RestConfPayload xml = new() { Encoding = RestConfEncoding.Xml, Content = $"""<alias xmlns="urn:loopback:ex">{decoded}</alias>""" };

		RestConfResponse posted = await harness.Client.PostAsync(target, new() { Path = $"ex:vault/secret={wire}", Body = json, DryRun = true }, Token);
		RestConfResponse patched = await harness.Client.PatchEditsAsync(
			target, new() { Path = "ex:vault", DryRun = true, Edits = [new() { EditId = "a", Operation = RestConfEditOperation.Merge, Target = $"/secret={wire}", Value = xml }] }, Token);

		Assert.Contains("********", posted.PlannedText, StringComparison.Ordinal);
		Assert.Contains("edit a: merge /secret=********", patched.PlannedText, StringComparison.Ordinal);
		Assert.All([posted.PlannedText, patched.PlannedText], plan =>
		{
			Assert.DoesNotContain(wire, plan, StringComparison.Ordinal);
			Assert.DoesNotContain(decoded, plan, StringComparison.Ordinal);
		});
	}

	private static RestConfPayload Entry(string note) =>
		new() { Encoding = RestConfEncoding.Json, Content = $$"""{"ex:secret":[{"name":"{{KEY}}","note":"{{note}}"}]}""" };

	private static RestConfContractHarness Harness()
	{
		RestConfContractHarness harness = new();
		harness.Server.Data.DefineList("secret", "name");
		harness.Server.Data.DefineList("user", "name");
		harness.Server.Data.Seed($$$"""{"ex:vault":{"secret":[{"name":"{{{KEY}}}","note":"n"}],"user":[{"name":"plain"}]}}""");
		return harness;
	}
}
