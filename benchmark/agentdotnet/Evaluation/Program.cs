// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Evaluation;

if (args is not ["measure", .. string[] arguments])
{
	await Console.Error.WriteLineAsync(MeasureOptions.USAGE).ConfigureAwait(false);
	return 1;
}

using CancellationTokenSource cancellation = new();

// Without this an interrupt ends the process before a changed source file is restored.
Console.CancelKeyPress += (_, eventArgs) =>
{
	eventArgs.Cancel = true;
	cancellation.Cancel();
};

return await MeasureVerb.RunAsync(arguments, new ProcessCommandRunner(), Console.Out, Console.Error, cancellation.Token).ConfigureAwait(false);
