// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The state of one evaluation: the data in scope and the work that is left.
/// </summary>
/// <param name="options">The limits of the engine.</param>
/// <param name="data">The data the rule reads.</param>
/// <param name="regexes">The regular expressions the engine has built.</param>
internal sealed class LogicEvaluation(JsonLogicEngineOptions options, LogicValue data, RegexCache regexes)
{
	private long _remaining = options.MaxWork;

	/// <summary>Gets the limits and the log of the engine.</summary>
	/// <value>The options.</value>
	public JsonLogicEngineOptions Options { get; } = options;

	/// <summary>Gets the regular expressions the engine has built.</summary>
	/// <value>The cache of the engine.</value>
	public RegexCache Regexes { get; } = regexes;

	/// <summary>Gets the data in scope; the operators that run a rule for each item set it for the time of the run.</summary>
	/// <value>The data <c>var</c> reads.</value>
	public LogicValue Data { get; set; } = data;

	/// <summary>
	/// Takes work from the budget of the evaluation.
	/// </summary>
	/// <param name="units">The units: one for each node, item or character handled.</param>
	/// <exception cref="JsonLogicException">Thrown when the budget is used up.</exception>
	public void Charge(int units = 1)
	{
		_remaining -= units;
		if (_remaining < 0)
		{
			throw new JsonLogicException("The evaluation needs more work than the limit of the engine allows.");
		}
	}
}
