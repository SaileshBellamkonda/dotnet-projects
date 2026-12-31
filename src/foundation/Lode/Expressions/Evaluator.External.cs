// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;

namespace GoldBull.Lode.Expressions;

/// <content>Calls, and what the program provides: host functions and imports.</content>
internal sealed partial class Evaluator
{
	/// <summary>The steps of a call of a host function, besides its sizes.</summary>
	private const int HOST_CALL_STEPS = 100;

	/// <summary>How long a resolver or function that ignores its token is waited for after the token is cancelled.</summary>
	private static readonly TimeSpan _grace = TimeSpan.FromSeconds(1);

	private IEnumerable<object> EvaluateCall(CallNode call, Scope scope, int level)
	{
		Enter(scope, call, 1);
		List<LodeNode> arguments = new(call.Arguments.Count);
		long read = 0;
		foreach (LodeNode argument in call.Arguments)
		{
			yield return Evaluate(argument, scope, level + 1);
			arguments.Add(_result);
			read += _measures.Of(_result).Units;
		}

		if (IsStandardFunction(call.Name))
		{
			Charge(scope, read);
			Count(scope, 1, call.At);
			LodeNode result = CallStandard(scope, call, arguments);
			Charge(scope, _measures.Of(result).Units);
			_result = result;
		}
		else
		{
			yield return CallHost(call, arguments, scope, level, read);
		}

		Leave(call, 1);
	}

	[SuppressMessage("Usage", "RCS1227:Validate arguments correctly", Justification = "The checks are of the document, and report their diagnostics when the step runs.")]
	private IEnumerable<object> CallHost(CallNode call, List<LodeNode> arguments, Scope scope, int level, long read)
	{
		if (_options.HostFunctions?.TryGet(call.Name, out LodeHostFunction? function) != true || function is null)
		{
			throw Error(scope, DiagnosticCodes.GBLD0405, call.At, call.Name);
		}

		ChargeSteps(scope, HOST_CALL_STEPS + (read / 64));
		if (_budget.HostTime <= TimeSpan.Zero)
		{
			throw Error(scope, DiagnosticCodes.GBLD0029, call.At, Limits.HostTimeout.ToString());
		}

		LodeNode? returned = null;
		bool failed = false;
		bool late = false;
		yield return new Pending(async () => (returned, failed, late) = await InvokeAsync(function, arguments, _cancellationToken).ConfigureAwait(false));
		if (late)
		{
			throw Error(scope, DiagnosticCodes.GBLD0029, call.At, Limits.HostTimeout.ToString());
		}

		// The failure text of the function is not reported: it may hold a secret.
		if (failed || returned is null)
		{
			throw Error(scope, DiagnosticCodes.GBLD0415, call.At, call.Name);
		}

		Validate(returned, scope, call);
		Copy(scope, returned, level, call.At);
		ChargeSteps(scope, _measures.Of(returned).Units / 64);
		_result = returned;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of a function of the program is GBLD0415.")]
	private async Task<(LodeNode? Value, bool Failed, bool Late)> InvokeAsync(LodeHostFunction function, List<LodeNode> arguments, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_budget.HostTime);
		abandon.CancelAfter(_budget.HostTime + _grace);
		long started = Stopwatch.GetTimestamp();
		try
		{
			// The function starts on another thread, so one that blocks does not hold the evaluation.
			CancellationToken token = timeout.Token;
			Task<LodeNode> call = Task.Run(() => function(arguments.AsReadOnly(), token).AsTask(), CancellationToken.None);
			LodeNode value = await call.WaitAsync(abandon.Token).ConfigureAwait(false);
			return (value, false, timeout.IsCancellationRequested);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			return (null, true, timeout.IsCancellationRequested);
		}
		finally
		{
			_budget.HostTime -= Stopwatch.GetElapsedTime(started);
		}
	}

	// What a function returns obeys the limits of a value that is written.
	private void Validate(LodeNode value, Scope scope, CallNode call)
	{
		Stack<LodeNode> pending = new();
		HashSet<LodeNode> seen = new(ReferenceEqualityComparer.Instance);
		pending.Push(value);
		while (pending.TryPop(out LodeNode? node))
		{
			if (!seen.Add(node))
			{
				continue;
			}

			switch (node)
			{
				case LodeDeferred:
					throw Error(scope, DiagnosticCodes.GBLD0415, call.At, call.Name);
				case LodeString text:
					CheckSize(scope, Encoding.UTF8.GetByteCount(text.Value), call.At);
					break;
				case LodeUri uri:
					CheckSize(scope, Encoding.UTF8.GetByteCount(uri.Text), call.At);
					break;
				case LodeBytes bytes:
					CheckSize(scope, bytes.Value.Length, call.At);
					break;
				case LodeNumber number when number.Text.Length > Limits.MaxNumberChars:
				case LodeInteger integer when integer.Value.GetBitLength() > 4L * Limits.MaxNumberChars:
					throw TooLong(scope, call.At);
				case LodeList list:
					foreach (LodeNode item in list.Items)
					{
						pending.Push(item);
					}

					break;
				case LodeMap map:
					foreach ((string key, LodeNode item) in map.Entries)
					{
						CheckName(scope, key, call.At);
						pending.Push(item);
					}

					break;
				case LodeTagged tagged:
					CheckName(scope, tagged.Name, call.At);
					if (tagged.Payload is not null)
					{
						pending.Push(tagged.Payload);
					}

					break;
				default:
					break;
			}
		}
	}

	private void CheckSize(Scope scope, int bytes, TextPosition at)
	{
		if (bytes > Limits.MaxStringBytes)
		{
			throw Error(scope, DiagnosticCodes.GBLD0013, at, Text(Limits.MaxStringBytes));
		}
	}

	private void CheckName(Scope scope, string name, TextPosition at)
	{
		if (Encoding.UTF8.GetByteCount(name) > Limits.MaxKeyBytes)
		{
			throw Error(scope, DiagnosticCodes.GBLD0014, at, Text(Limits.MaxKeyBytes));
		}
	}

	private IEnumerable<object> EvaluateImport(ImportNode import, Scope scope, int level)
	{
		SourceDocument importer = scope.Document;
		if (importer.Depth + 1 > Limits.MaxImportDepth)
		{
			throw Error(scope, DiagnosticCodes.GBLD0018, import.At, Text(Limits.MaxImportDepth));
		}

		if (!_budget.TryCountImport())
		{
			throw Error(scope, DiagnosticCodes.GBLD0017, import.At, Text(Limits.MaxImports));
		}

		string reference = DiagnosticFactory.Clean(import.Reference, 80);
		if (_options.ImportResolver is not { } resolver)
		{
			throw Error(scope, DiagnosticCodes.GBLD0410, import.ReferenceAt, reference);
		}

		if (_budget.ResolveTime <= TimeSpan.Zero)
		{
			throw Error(scope, DiagnosticCodes.GBLD0025, import.ReferenceAt, Limits.ResolveTimeout.ToString());
		}

		LodeImportResult? answer = null;
		bool late = false;
		yield return new Pending(async () => (answer, late) = await ResolveAsync(resolver, import.Reference, importer.Source, _cancellationToken).ConfigureAwait(false));
		if (late)
		{
			throw Error(scope, DiagnosticCodes.GBLD0025, import.ReferenceAt, Limits.ResolveTimeout.ToString());
		}

		if (answer?.Status == LodeImportStatus.Blocked)
		{
			throw Error(scope, DiagnosticCodes.GBLD0413, import.ReferenceAt, reference);
		}

		if (answer?.Status != LodeImportStatus.Loaded)
		{
			throw Error(scope, DiagnosticCodes.GBLD0410, import.ReferenceAt, reference);
		}

		yield return EvaluateImported(answer, import, scope, level);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of a resolver is GBLD0410.")]
	private async Task<(LodeImportResult? Answer, bool Late)> ResolveAsync(ILodeImportResolver resolver, string reference, string? source, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_budget.ResolveTime);
		abandon.CancelAfter(_budget.ResolveTime + _grace);
		int maxBytes = _budget.NextImportBytes;
		long started = Stopwatch.GetTimestamp();
		try
		{
			CancellationToken token = timeout.Token;
			Task<LodeImportResult> call = Task.Run(() => resolver.ResolveAsync(reference, source, maxBytes, token).AsTask(), CancellationToken.None);
			LodeImportResult answer = await call.WaitAsync(abandon.Token).ConfigureAwait(false);
			return (answer, timeout.IsCancellationRequested);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			return (null, timeout.IsCancellationRequested);
		}
		finally
		{
			_budget.ResolveTime -= Stopwatch.GetElapsedTime(started);
		}
	}

	// The diagnostic of the limit that the document is above.
	private EvaluationException Oversize(LodeImportResult loaded, ImportNode import, Scope scope)
	{
		int length = loaded.Content.Length;
		if (length > _budget.MaxImportBytes)
		{
			return Error(scope, DiagnosticCodes.GBLD0514, import.ReferenceAt, Text(_budget.MaxImportBytes.Value));
		}

		return length > Limits.MaxDocumentBytes
			? new EvaluationException(DiagnosticFactory.Create(DiagnosticCodes.GBLD0010, 0, 0, -1, string.Empty, loaded.Source, Text(Limits.MaxDocumentBytes)))
			: Error(scope, DiagnosticCodes.GBLD0019, import.At, Text(Limits.MaxTotalBytes));
	}

	private IEnumerable<object> EvaluateImported(LodeImportResult loaded, ImportNode import, Scope scope, int level)
	{
		SourceDocument importer = scope.Document;
		// Nothing has been counted since the resolver was called, so this is the number that it was given.
		if (loaded.Content.Length > _budget.NextImportBytes)
		{
			throw Oversize(loaded, import, scope);
		}

		_budget.TryCountInputBytes(loaded.Content.Length);

		for (SourceDocument? above = importer; above is not null; above = above.Parent)
		{
			if (string.Equals(above.Source, loaded.Source, StringComparison.Ordinal))
			{
				throw Error(scope, DiagnosticCodes.GBLD0411, import.ReferenceAt, DiagnosticFactory.Clean(loaded.Source, 80));
			}
		}

		SourceDocument document = new(loaded.Content, loaded.Source, importer);
		LodeNode root = Parse(loaded.Content, loaded.Source, out bool deferred, scope, import.At);
		if (deferred)
		{
			NameCheck.Run(root, _options.HostFunctions, document);
		}

		Imported[import] = (root, document);
		Scope outer = new(null, document);
		Cell cell = new(root, outer, level, import.Alias);
		outer.Root = cell;
		yield return Demand(cell, import.ReferenceAt, scope);
	}

	private LodeNode Parse(ReadOnlyMemory<byte> content, string? source, out bool deferred, Scope scope, TextPosition at)
	{
		LodeReadResult result = LodeEvaluator.Read(content, _options, source, _budget.RemainingNodes, out DocumentParser syntax, out int nodes);
		if (result.Document is not { } root)
		{
			throw new EvaluationException(result.Diagnostics.First(static diagnostic => diagnostic.Severity == LodeDiagnosticSeverity.Error));
		}

		Warnings.AddRange(result.Diagnostics);
		Count(scope, nodes, at);
		deferred = syntax.HasDeferred;
		return root;
	}
}
