// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>Workflow steps that read, write and reshape CSV, XML and JSON data.</summary>
public interface ITransformSteps
{
	/// <summary>Reads CSV, XML or JSON into a JSON value.</summary>
	/// <param name="request">What to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value and its item count.</returns>
	/// <exception cref="StepFailureException">
	/// The path is refused, the source cannot be read or is not valid for its format, it holds a document type definition, the expression cannot be
	/// used, or a limit is passed.
	/// </exception>
	[Step(Name = "Transform/Parse", Version = "V1", Label = "Parse data",
		Description = "Reads CSV, XML or JSON from text or a file into a JSON value.", ConnectionsMarked = true)]
	Task<TransformParseResultV1> ParseV1Async(TransformParseRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Writes a JSON value as CSV, XML or JSON.</summary>
	/// <param name="request">What to write, and where.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the text or the path of the written file.</returns>
	/// <exception cref="StepFailureException">The path is refused, the value cannot be written in the format, or the result passes the limit.</exception>
	[Step(Name = "Transform/Format", Version = "V1", Label = "Format data",
		Description = "Writes a JSON value as CSV, XML or JSON, to text or a file.", ConnectionsMarked = true)]
	Task<TransformFormatResultV1> FormatV1Async(TransformFormatRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Converts CSV, XML or JSON to another of these formats.</summary>
	/// <param name="request">What to convert, and where to write it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the text or the path of the written file.</returns>
	/// <exception cref="StepFailureException">
	/// A path is refused, the source cannot be read or is not valid for its format, its value cannot be written in the new format, XML to be written as CSV
	/// holds anything but one repeated element below its root, or a limit is passed.
	/// </exception>
	[Step(Name = "Transform/Convert", Version = "V1", Label = "Convert data",
		Description = "Converts CSV, XML or JSON text or files into another of these formats.", ConnectionsMarked = true)]
	Task<TransformFormatResultV1> ConvertV1Async(TransformConvertRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Reshapes a value with a JMESPath expression.</summary>
	/// <param name="request">The value and the expression.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the new value.</returns>
	/// <exception cref="StepFailureException">The expression cannot be used, or the input or the result passes a limit.</exception>
	[Step(Name = "Transform/Map", Version = "V1", Label = "Map data",
		Description = "Reshapes a JSON value with a JMESPath expression.", ConnectionsMarked = true)]
	Task<TransformMapResultV1> MapV1Async(TransformMapRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Fills the placeholders of a text template.</summary>
	/// <param name="request">The template, the data and the escaping.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the text.</returns>
	/// <exception cref="StepFailureException">A placeholder is not closed or its expression cannot be used, or a limit is passed.</exception>
	[Step(Name = "Transform/Template", Version = "V1", Label = "Fill a template",
		Description = "Puts values picked by JMESPath expressions into a text template, with escaping.", ConnectionsMarked = true)]
	Task<TransformTemplateResultV1> TemplateV1Async(TransformTemplateRequestV1 request, CancellationToken cancellationToken = default);
}
