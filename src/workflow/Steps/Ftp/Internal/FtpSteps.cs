// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>The implementation of <see cref="IFtpSteps"/> over a connection of type <c>ftp</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the server says.</param>
/// <param name="connector">Opens the signed-in session.</param>
/// <param name="options">The limits and the allowed folders of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">The meter factory of the host.</param>
internal sealed class FtpSteps(
	IConnectionSource connections, IConnectionRedactor redactor, FtpConnector connector, FtpStepOptions options,
	ILogger<FtpSteps>? logger, IMeterFactory? meterFactory) : IFtpSteps
{
	internal IConnectionSource Connections { get; } = connections;

	internal IConnectionRedactor Redactor { get; } = redactor;

	internal FtpConnector Connector { get; } = connector;

	internal FtpStepOptions Options { get; } = options;

	internal ILogger<FtpSteps>? Logger { get; } = logger;

	internal IMeterFactory? MeterFactory { get; } = meterFactory;

	/// <inheritdoc/>
	public Task<FtpTransferResultV1> UploadV1Async(FtpUploadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpTransferResultV1> DownloadV1Async(FtpDownloadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpListResultV1> ListV1Async(FtpListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpExistsResultV1> ExistsV1Async(FtpExistsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpMoveResultV1> MoveV1Async(FtpMoveRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpDeleteResultV1> DeleteV1Async(FtpDeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FtpCreateDirectoryResultV1> CreateDirectoryV1Async(
		FtpCreateDirectoryRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
