// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// The spans and metrics of the SFTP client, under the activity source and the meter <c>GoldBull.Ssh.Sftp.Client</c>.
/// </summary>
/// <remarks>
/// <para>
/// No tag holds a path, a name, data or an error message: a failure is named by the type of its exception. The size of a
/// transfer is on its span only.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshSftpClientTelemetry
{
	/// <summary>A transfer to the server.</summary>
	public const string UPLOAD = "upload";

	/// <summary>A transfer from the server.</summary>
	public const string DOWNLOAD = "download";

	private const string NAME = "GoldBull.Ssh.Sftp.Client";
	private const string DIRECTION = "ssh.sftp.transfer.direction";
	private const string ERROR_TYPE = "error.type";

	private static readonly ActivitySource Source = new(NAME);
	private static readonly Meter Instruments = new(NAME);

	private static readonly Histogram<double> TransferDuration = Instruments.CreateHistogram(
		"ssh.sftp.client.transfer.duration",
		unit: "s",
		description: "The time the transfer of one file takes.",
		tags: null,
		advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.01, 0.05, 0.1, 0.5, 1, 5, 10, 30, 60, 300, 600, 3600] });

	private static readonly Counter<long> TransferredBytes =
		Instruments.CreateCounter<long>("ssh.sftp.client.transfer.io", "By", "The bytes of files that transfers put in place.");

	public static Activity? StartTransfer(string direction) =>
		Source.StartActivity("ssh.sftp.transfer", ActivityKind.Client)?.SetTag(DIRECTION, direction);

	public static void CountBytes(string direction, long count) => TransferredBytes.Add(count, new TagList { { DIRECTION, direction } });

	/// <summary>Ends what measures the transfer of one file.</summary>
	/// <param name="span">The span of the transfer, which the caller disposes.</param>
	/// <param name="direction"><see cref="UPLOAD"/> or <see cref="DOWNLOAD"/>.</param>
	/// <param name="bytes">The bytes it put in place.</param>
	/// <param name="duration">The time it took.</param>
	/// <param name="failure">What ended it, when it failed.</param>
	public static void EndTransfer(Activity? span, string direction, long bytes, TimeSpan duration, Exception? failure)
	{
		TagList tags = new() { { DIRECTION, direction } };
		_ = span?.SetTag("ssh.sftp.transfer.bytes", bytes);

		if (failure is not null)
		{
			string errorType = failure.GetType().FullName ?? failure.GetType().Name;
			tags.Add(ERROR_TYPE, errorType);
			_ = span?.SetTag(ERROR_TYPE, errorType).SetStatus(ActivityStatusCode.Error);
		}

		TransferDuration.Record(duration.TotalSeconds, tags);
	}
}
