// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The RESTCONF client: options bound by the source-generated binder, the client resolved from the container of its credential domain, and a read in JSON, a read in XML, a replacement and a read of a resource
/// that is not there (RFC 8040 sections 4.3 and 4.5), all over the in-memory device that stands in for the connection.
/// </summary>
internal static class RestConfStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("restconf");
		RestConfOptions options = host.Provider.GetRequiredService<IOptionsMonitor<RestConfOptions>>().Get(SmokeHost.RESTCONF_KEY);
		SmokeOutput.Fact("root path", options.RootPath ?? "(none)");
		SmokeOutput.Fact("authentication", options.AuthenticationMode.ToString());
		SmokeOutput.Fact("trust", options.Tls.TrustMode.ToString());

		IRestConfClient client = host.RestConfClient();
		DeviceTarget target = new(ScriptedRestConfDevice.HOST) { DeviceKey = ScriptedRestConfDevice.HOST };

		RestConfResponse json = await client.GetAsync(target, new() { Path = ScriptedRestConfDevice.RESOURCE }, cancellationToken);
		SmokeOutput.Fact("get json", Describe(json));
		SmokeOutput.Fact("get json entity tag", json.ETag ?? "(none)");
		SmokeOutput.Check("the JSON read holds the interface", json.Payload?.Content.Contains("\"eth0\"", StringComparison.Ordinal) == true);

		RestConfResponse xml = await client.GetAsync(target, new() { Path = ScriptedRestConfDevice.RESOURCE, Encoding = RestConfEncoding.Xml }, cancellationToken);
		SmokeOutput.Fact("get xml", Describe(xml));
		SmokeOutput.Check("the XML read holds the interface", xml.Payload?.Content.Contains("<mtu>1500</mtu>", StringComparison.Ordinal) == true);

		RestConfPayload body = new() { Encoding = RestConfEncoding.Json, Content = """{"ietf-interfaces:interface":[{"name":"eth0","mtu":9000}]}""" };
		RestConfResponse put = await client.PutAsync(target, new() { Path = ScriptedRestConfDevice.RESOURCE, Body = body }, cancellationToken);
		SmokeOutput.Fact("put", Describe(put));

		RestConfResponse missing = await client.GetAsync(target, new() { Path = "ietf-interfaces:interfaces/interface=eth9" }, cancellationToken);
		SmokeOutput.Fact("get missing", Describe(missing));

		foreach (ScriptedRestConfDevice.Received request in host.RestConfDevice.Requests)
		{
			SmokeOutput.Fact("device saw", $"{request.Method} {request.Path} {request.ContentType ?? "-"} body {SmokeOutput.Number(request.BodyLength)} authorized {SmokeOutput.YesNo(request.Authorized)}");
		}

		SmokeOutput.Check("every request carried credentials", host.RestConfDevice.Requests.All(static request => request.Authorized));
		SmokeOutput.Check("no log entry carries the password", SmokeLogs.Entries.All(static entry => !entry.Message.Contains(ScriptedRestConfDevice.ACCOUNT_PASSWORD, StringComparison.Ordinal)));
	}

	private static string Describe(RestConfResponse response) =>
		$"status {SmokeOutput.Number(response.StatusCode)}, found {SmokeOutput.YesNo(response.Found)}, encoding {response.Payload?.Encoding.ToString() ?? "(none)"}, truncated {SmokeOutput.YesNo(response.Truncated)}";
}
