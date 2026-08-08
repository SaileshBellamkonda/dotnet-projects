// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Finds the problems of the structure of a template: states that can never be entered, fields that are never recorded, rules
/// that repeat an earlier rule, rules that follow a rule which matches every line, and carried fields that the end of the input can
/// emit on their own.
/// </summary>
/// <remarks>
/// <para>
/// A finding about a state or a field is positioned at the line and column of its name. A finding about a rule is positioned at
/// the line of the rule with column 0, because a compiled rule keeps its line and no column.
/// </para>
/// <para>
/// A rule is dead when an earlier rule of its state matches every line and has a flow action other than <c>fall-through</c>, or
/// none, because every line is then consumed before it is tried. The carry trap is a template that emits at the end of the input,
/// carries a field and requires no field: the pending record can then hold nothing but carried values and still be emitted. It is
/// one finding for a template, at the first carried field.
/// </para>
/// </remarks>
internal static class StructureFindings
{
	/// <summary>
	/// Adds the findings of <c>TX0601</c>, <c>TX0602</c>, <c>TX0603</c>, <c>TX0607</c> and <c>TX0608</c> in this order.
	/// </summary>
	/// <param name="template">The template.</param>
	/// <param name="findings">The list that receives the findings.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each state is examined and before each rule that may match every line.</param>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	internal static void Collect(TextExtractTemplate template, List<Diagnostic> findings, CancellationToken cancellationToken)
	{
		CompiledState[] states = template.States;
		bool[] reached = Reach(states);
		bool[] targeted = new bool[states.Length];
		bool[] referenced = new bool[template.FieldTable.Length];
		bool[] recorded = new bool[template.FieldTable.Length];
		for (int s = 0; s < states.Length; s++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			foreach (CompiledRule rule in states[s].Rules)
			{
				if (rule.FlowAction == FlowAction.Goto)
				{
					targeted[rule.GotoStateIndex] = true;
				}

				foreach (RuleFieldReference reference in rule.References)
				{
					referenced[reference.FieldIndex] = true;
					recorded[reference.FieldIndex] |= reached[s] && rule.FlowAction != FlowAction.Abort;
				}
			}
		}

		// A state that no goto names is left to the warning of reading (TX0206).
		for (int s = 1; s < states.Length; s++)
		{
			if (!reached[s] && targeted[s])
			{
				findings.Add(DiagnosticFactory.StateNeverEntered(states[s].Line, states[s].Column, states[s].Name));
			}
		}

		// A field that no rule references is left to the warning of reading (TX0112).
		for (int f = 0; f < referenced.Length; f++)
		{
			if (referenced[f] && !recorded[f])
			{
				FieldDefinition field = template.FieldTable[f];
				findings.Add(DiagnosticFactory.FieldNeverRecorded(field.NameLine, field.NameColumn, field.Name));
			}
		}

		for (int s = 0; s < states.Length; s++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			CollectDuplicateRules(states[s], findings);
		}

		foreach (CompiledState state in states)
		{
			CollectDeadRules(state, findings, cancellationToken);
		}

		CollectCarryTrap(template, findings);
	}

	private static void CollectDeadRules(CompiledState state, List<Diagnostic> findings, CancellationToken cancellationToken)
	{
		int catchAllLine = 0;
		foreach (CompiledRule rule in state.Rules)
		{
			if (catchAllLine != 0)
			{
				findings.Add(DiagnosticFactory.DeadRuleAfterCatchAll(rule.TemplateLine, 0, catchAllLine, state.Name));
				continue;
			}

			cancellationToken.ThrowIfCancellationRequested();
			if (rule.FlowAction != FlowAction.FallThrough && PatternFindings.MatchesEveryLine(rule))
			{
				catchAllLine = rule.TemplateLine;
			}
		}
	}

	private static void CollectCarryTrap(TextExtractTemplate template, List<Diagnostic> findings)
	{
		if (template.AtEnd != AtEndBehavior.Emit || template.RequiredFieldIndices.Length > 0)
		{
			return;
		}

		foreach (FieldDefinition field in template.FieldTable)
		{
			if (field.IsCarry)
			{
				findings.Add(DiagnosticFactory.CarryEmitsAtEnd(field.NameLine, field.NameColumn, field.Name));
				return;
			}
		}
	}

	private static bool[] Reach(CompiledState[] states)
	{
		// A template that was read has at least one state, and the first is the one a run starts in.
		bool[] reached = new bool[states.Length];
		int[] queue = new int[states.Length];
		int head = 0;
		int tail = 0;
		reached[0] = true;
		queue[tail++] = 0;
		while (head < tail)
		{
			foreach (CompiledRule rule in states[queue[head++]].Rules)
			{
				int target = rule.GotoStateIndex;
				if (rule.FlowAction == FlowAction.Goto && !reached[target])
				{
					reached[target] = true;
					queue[tail++] = target;
				}
			}
		}

		return reached;
	}

	private static void CollectDuplicateRules(CompiledState state, List<Diagnostic> findings)
	{
		Dictionary<(string Pattern, RecordAction Record, FlowAction Flow, int Target, string? Abort), int> firstLines = [];
		foreach (CompiledRule rule in state.Rules)
		{
			(string, RecordAction, FlowAction, int, string?) key = (rule.WrappedPattern, rule.RecordAction, rule.FlowAction, rule.GotoStateIndex, rule.AbortText);
			if (firstLines.TryGetValue(key, out int firstLine))
			{
				findings.Add(DiagnosticFactory.DuplicateRule(rule.TemplateLine, 0, firstLine, state.Name));
			}
			else
			{
				firstLines.Add(key, rule.TemplateLine);
			}
		}
	}
}
