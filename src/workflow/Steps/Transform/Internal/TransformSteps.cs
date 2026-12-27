// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>The implementation of <see cref="ITransformSteps"/>.</summary>
/// <param name="options">The options of this registration.</param>
/// <param name="jmesPath">The engine that evaluates expressions.</param>
internal sealed class TransformSteps(TransformStepOptions options, IJmesPathEngine jmesPath) : ITransformSteps
{
	/// <summary>Gets the options of this registration.</summary>
	/// <value>The options.</value>
	internal TransformStepOptions Options { get; } = options;

	/// <summary>Gets the engine that evaluates expressions.</summary>
	/// <value>The JMESPath engine.</value>
	internal IJmesPathEngine JmesPath { get; } = jmesPath;

	/// <inheritdoc/>
	public Task<TransformParseResultV1> ParseV1Async(TransformParseRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<TransformFormatResultV1> FormatV1Async(TransformFormatRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<TransformFormatResultV1> ConvertV1Async(TransformConvertRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<TransformMapResultV1> MapV1Async(TransformMapRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<TransformTemplateResultV1> TemplateV1Async(TransformTemplateRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
