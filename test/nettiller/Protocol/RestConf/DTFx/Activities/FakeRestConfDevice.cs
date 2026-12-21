// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// A device that keeps data resources and answers a <see cref="FakeRestConfClient"/> the way a RESTCONF server does, so that a test can run an activity twice and compare what the device holds, which is what redelivering an activity does.
/// </summary>
/// <remarks>
/// <para>
/// The rules are those of RFC 8040 that the idempotency of the activities rests on: a PUT creates (201) or replaces (204), a PATCH of a resource that does not exist is refused with 404, a DELETE of a resource that does not exist is refused with 404, and
/// a POST creates the child that its body names under the parent that the path names (201 and a location) and is refused with 409 when the child exists. A refusal is the <see cref="DeviceConfigException"/> that the real client raises for these statuses, and
/// the device state is untouched by it.
/// </para>
/// </remarks>
internal sealed class FakeRestConfDevice
{
	private readonly Dictionary<string, string> _data = new(StringComparer.Ordinal);

	/// <summary>Gets the resources that the device holds.</summary>
	/// <value>The paths and their bodies, in path order.</value>
	internal IReadOnlyDictionary<string, string> Data => _data.OrderBy(static pair => pair.Key, StringComparer.Ordinal).ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal);

	/// <summary>Stores a resource without a call.</summary>
	/// <param name="path">The path.</param>
	/// <param name="body">The body.</param>
	internal void Seed(string path, string body) => _data[path] = body;

	/// <summary>Attaches the device to a client.</summary>
	/// <param name="client">The client.</param>
	/// <returns>The client.</returns>
	internal FakeRestConfClient Serve(FakeRestConfClient client)
	{
		ArgumentNullException.ThrowIfNull(client);

		client.Handler = (call, _) => Task.FromResult(Answer(call));
		return client;
	}

	private static DeviceConfigException Refusal(int status) => new($"The device answered the request with status {status}.") { DeviceStateImpact = DeviceStateImpact.None };

	private static RestConfResponse Answered(int status, string? body = null, string? location = null) => new()
	{
		StatusCode = status,
		Found = true,
		Location = location,
		Payload = body is null ? null : new RestConfPayload { Encoding = RestConfEncoding.Json, Content = body },
	};

	private RestConfResponse Answer(FakeRestConfClient.Call call)
	{
		RestConfRequest request = call.Request!;
		string path = request.Path;
		string? body = request.Body?.Content;
		switch (call.Verb)
		{
			case FakeRestConfClient.GET:
				return _data.TryGetValue(path, out string? held) ? Answered(200, held) : new RestConfResponse { StatusCode = 404, Found = false };
			case FakeRestConfClient.PUT:
				bool created = !_data.ContainsKey(path);
				_data[path] = body!;
				return Answered(created ? 201 : 204);
			case FakeRestConfClient.PATCH:
				if (!_data.ContainsKey(path))
				{
					throw Refusal(404);
				}

				_data[path] = body!;
				return Answered(204);
			case FakeRestConfClient.POST:
				string child = $"{path}/{body}";
				if (!_data.TryAdd(child, body!))
				{
					throw Refusal(409);
				}

				return Answered(201, location: child);
			case FakeRestConfClient.DELETE:
				return _data.Remove(path) ? Answered(204) : throw Refusal(404);
			default:
				throw new NotSupportedException();
		}
	}
}
