// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>The spans and metrics of the endpoint. None holds a destination, a credential or a forwarded byte.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshHttpConnectTelemetry
{
	private const string NAME = "GoldBull.Ssh.Tunnels.HttpConnect";
	private const string ERROR_TYPE = "error.type";
	private const string STATUS = "http.response.status_code";

	private static readonly ActivitySource Source = new(NAME);
	private static readonly Meter Instruments = new(NAME);

	private static readonly UpDownCounter<long> OpenConnections =
		Instruments.CreateUpDownCounter<long>("ssh.forwarding.connections", "{connection}", "The HTTP CONNECT tunnels that are being forwarded.");

	private static readonly Counter<long> Attempts =
		Instruments.CreateCounter<long>("ssh.forwarding.attempts", "{attempt}", "The HTTP requests that were answered.");

	public static Activity? StartOpen() => Source.StartActivity("ssh.forwarding.open", ActivityKind.Client);

	public static void CountOpen(int change) => OpenConnections.Add(change);

	public static void CountAnswer(int status) => Attempts.Add(1, new KeyValuePair<string, object?>(STATUS, status));

	public static void Fail(Activity? span, Exception failure)
	{
		span?.SetTag(ERROR_TYPE, ErrorType(failure)).SetStatus(ActivityStatusCode.Error);
	}

	public static string ErrorType(Exception failure) => failure.GetType().FullName ?? failure.GetType().Name;
}
