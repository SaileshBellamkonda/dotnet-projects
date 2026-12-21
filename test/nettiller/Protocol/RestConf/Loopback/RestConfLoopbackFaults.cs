// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Loopback;

/// <summary>What goes wrong with one request.</summary>
internal enum RestConfFaultKind
{
	Status,
	WrongStatus,
	MalformedBody,
	WrongContentType,
	BodyOfLength,
	CutBody,
	SlowBody,
	Redirect,
	ConnectionFailure,
	HostMetaLinks,
	HostMetaBody,
	ErrorBody,
}

/// <summary>A fault of the loopback server. A <see cref="Status"/> fault refuses the request and changes nothing; the others damage the answer to a request that was carried out, except a connection failure.</summary>
internal sealed record RestConfFault(RestConfFaultKind Kind, int Number = 0, string? Text = null, TimeSpan Delay = default, string? ContentType = null)
{
	public static RestConfFault MalformedBody { get; } = new(RestConfFaultKind.MalformedBody);

	public static RestConfFault WrongContentType { get; } = new(RestConfFaultKind.WrongContentType);

	public static RestConfFault CutBody { get; } = new(RestConfFaultKind.CutBody);

	public static RestConfFault ConnectionFailure { get; } = new(RestConfFaultKind.ConnectionFailure);

	/// <summary>An error status with an <c>errors</c> body; <paramref name="tag"/> replaces the usual <c>error-tag</c> of the status.</summary>
	public static RestConfFault Status(int status, string? tag = null) => new(RestConfFaultKind.Status, status, tag);

	/// <summary>Answers with a status and a body of the test instead of serving the request.</summary>
	public static RestConfFault ErrorBody(int status, string body, string contentType = "application/yang-data+json") =>
		new(RestConfFaultKind.ErrorBody, status, body, ContentType: contentType);

	/// <summary>The right body under another status.</summary>
	public static RestConfFault WrongStatus(int status) => new(RestConfFaultKind.WrongStatus, status);

	public static RestConfFault BodyOfLength(int bytes) => new(RestConfFaultKind.BodyOfLength, bytes);

	public static RestConfFault SlowBody(TimeSpan delay) => new(RestConfFaultKind.SlowBody, Delay: delay);

	public static RestConfFault Redirect(string location, int status = 302) => new(RestConfFaultKind.Redirect, status, location);

	public static RestConfFault HostMetaLinks(int count) => new(RestConfFaultKind.HostMetaLinks, count);

	/// <summary>Answers host-meta with the given document.</summary>
	public static RestConfFault HostMetaBody(string document) => new(RestConfFaultKind.HostMetaBody, Text: document);
}

/// <summary>The faults that wait for a request. Each is used once, by the first request that it matches, in the order they were added.</summary>
internal sealed class RestConfLoopbackFaults
{
	private readonly Lock _gate = new();

	private readonly List<(RestConfFault Fault, Func<HttpRequestMessage, bool>? When)> _waiting = [];

	public void Add(RestConfFault fault, Func<HttpRequestMessage, bool>? when = null)
	{
		lock (_gate)
		{
			_waiting.Add((fault, when));
		}
	}

	public RestConfFault? Take(HttpRequestMessage request)
	{
		lock (_gate)
		{
			int index = _waiting.FindIndex(entry => entry.When?.Invoke(request) != false);
			if (index < 0)
			{
				return null;
			}

			RestConfFault fault = _waiting[index].Fault;
			_waiting.RemoveAt(index);
			return fault;
		}
	}
}
