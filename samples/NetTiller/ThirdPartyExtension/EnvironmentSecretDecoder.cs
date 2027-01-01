// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// A secret decoder that reads environment variables, for the scheme <c>env</c>: the credential <c>secret:env:NETTILLER_DEVICE_PASSWORD</c> stands for the value of the variable <c>NETTILLER_DEVICE_PASSWORD</c>. A host adds it
/// with <see cref="SampleBuilderExtensions.AddSampleEnvironmentSecrets"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a sample, and what a decoder may read is a decision of the host.</b> The environment of a process holds more than credentials, and whoever can write a credential (the options, the data of a target) could
/// otherwise read any variable into a login. So the decoder reads only a variable whose name starts with the prefix it is given (<see cref="DEFAULT_PREFIX"/> unless the constructor says otherwise), compared ordinally, so
/// the case of the name matters on every platform. Any other name, a name that cannot be the name of a variable (it holds <c>=</c> or a control character), a variable that is not set and a variable that is empty are answered
/// with <see langword="null"/>, which the client reports with fixed text that names the scheme and the credential; the environment is not even asked for a name that the prefix refuses. A host that wants other rules writes its
/// own decoder.
/// </para>
/// <para>
/// The environment is read through a <see cref="Func{T, TResult}"/> (<see cref="Environment.GetEnvironmentVariable(string)"/> unless the constructor is given another), so that a test supplies a table and never touches the
/// environment of the process. The decoder is sealed and holds only read-only fields, so it is safe for concurrent calls as long as the function is. It returns the value exactly as it is, without trimming it, and it never logs
/// or prints the reference or the value or puts either in the message of an exception: it throws only for a <see langword="null"/> reference or a canceled token.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class EnvironmentSecretDecoder : ISecretDecoder
{
	/// <summary>The scheme of the decoder: <c>secret:env:&lt;NAME&gt;</c>.</summary>
	public const string SCHEME_NAME = "env";

	/// <summary>The prefix that a variable name must start with when the constructor is not given another.</summary>
	public const string DEFAULT_PREFIX = "NETTILLER_";

	private readonly string _prefix;

	private readonly Func<string, string?> _getVariable;

	/// <summary>Initializes a new instance of the <see cref="EnvironmentSecretDecoder"/> class.</summary>
	/// <param name="prefix">The prefix that a variable name must start with to be read, compared ordinally; <see cref="DEFAULT_PREFIX"/> by default. It is not empty, because an empty prefix would let the decoder read every variable.</param>
	/// <param name="getVariable">The function that reads a variable and returns <see langword="null"/> for one that is not set, or <see langword="null"/> for <see cref="Environment.GetEnvironmentVariable(string)"/>. It must be safe for concurrent calls.</param>
	/// <exception cref="ArgumentException"><paramref name="prefix"/> is <see langword="null"/> or empty.</exception>
	public EnvironmentSecretDecoder(string prefix = DEFAULT_PREFIX, Func<string, string?>? getVariable = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(prefix);

		_prefix = prefix;
		_getVariable = getVariable ?? Environment.GetEnvironmentVariable;
	}

	/// <inheritdoc/>
	public string Scheme => SCHEME_NAME;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>The read is synchronous, so the token is observed once, before the environment is asked.</remarks>
	public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(reference);

		cancellationToken.ThrowIfCancellationRequested();

		if (!reference.StartsWith(_prefix, StringComparison.Ordinal) || !CanBeAVariableName(reference))
		{
			return ValueTask.FromResult<string?>(null);
		}

		string? value = _getVariable(reference);
		return ValueTask.FromResult<string?>(string.IsNullOrEmpty(value) ? null : value);
	}

	// A name with an equals sign or a control character (the NUL included) is not a variable on any platform, and some platforms read such a name as a shorter one.
	private static bool CanBeAVariableName(string name)
	{
		foreach (char character in name)
		{
			if (character == '=' || char.IsControl(character))
			{
				return false;
			}
		}

		return true;
	}
}
