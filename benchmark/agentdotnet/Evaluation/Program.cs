// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Evaluation;

if (args is not [("measure" or "inject" or "check-selection" or "record" or "compare") and string verb, .. string[] arguments])
{
	await Console.Error.WriteLineAsync(MeasureOptions.USAGE).ConfigureAwait(false);
	await Console.Error.WriteLineAsync(InjectVerb.USAGE).ConfigureAwait(false);
	await Console.Error.WriteLineAsync(CheckSelectionVerb.USAGE).ConfigureAwait(false);
	await Console.Error.WriteLineAsync(RecordVerb.USAGE).ConfigureAwait(false);
	await Console.Error.WriteLineAsync(CompareVerb.USAGE).ConfigureAwait(false);
	return 1;
}

using CancellationTokenSource cancellation = new();

// Without this an interrupt ends the process before a changed source file is restored or a worktree removed.
Console.CancelKeyPress += (_, eventArgs) =>
{
	eventArgs.Cancel = true;
	cancellation.Cancel();
};

ProcessCommandRunner runner = new();
return verb switch
{
	"measure" => await MeasureVerb.RunAsync(arguments, runner, Console.Out, Console.Error, cancellation.Token).ConfigureAwait(false),
	"inject" => await InjectVerb.RunAsync(arguments, runner, Console.Out, Console.Error, cancellation.Token).ConfigureAwait(false),
	"record" => await RecordVerb.RunAsync(arguments, Console.Out, Console.Error, cancellation.Token).ConfigureAwait(false),
	"compare" => await CompareVerb.RunAsync(arguments, Console.Out, Console.Error, cancellation.Token).ConfigureAwait(false),
	_ => await CheckSelectionVerb.RunAsync(arguments, Console.Out, Console.Error, cancellation.Token).ConfigureAwait(false),
};
