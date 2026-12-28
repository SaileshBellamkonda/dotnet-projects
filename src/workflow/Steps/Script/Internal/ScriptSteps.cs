// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Script.Internal;

/// <summary>The implementation of <see cref="IScriptSteps"/>.</summary>
internal sealed class ScriptSteps : IScriptSteps
{
	/// <inheritdoc/>
	public Task<ScriptRunResultV1> RunV1Async(ScriptRunRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
