// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The part of <see cref="DescriptorFlows"/> that logs in with a dialog in the session, as <see cref="DialogLoginSpec"/> describes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Messages.</b> Every exception has a fixed message that quotes neither a credential nor a line of the device.
/// </para>
/// <para>
/// <b>Starting up.</b> A device that answers the typed credentials with the text of <see cref="PromptSpec.StartingUpPattern"/> is still starting: that is no failed login, so it is reported as a retriable connection failure.
/// </para>
/// </remarks>
internal static partial class DescriptorFlows
{
	private const string DEVICE_CLOSED_MESSAGE = "Dialog login failed: the device closed the connection before login completed.";

	private const string USER_NAME_NOT_ONE_LINE_MESSAGE = "The user name must be one line of printable text.";

	private const string CREDENTIALS_AGAIN_MESSAGE =
		"Dialog login failed: the device asked for the credentials again after the password was already sent once; it is never sent a second time, to avoid locking the account.";

	private const string CREDENTIALS_REFUSED_MESSAGE = "Dialog login failed: the device refused the credentials.";

	private const string NO_PASSWORD_MESSAGE = "Dialog login failed: the device reports that no password is configured for this account.";

	// The key that wakes a silent device: a lone carriage return is one key. A line feed behind it would arrive as a second one, which could answer a prompt that the first one brought up.
	private const string WAKE_KEY = "\r";

	/// <summary>Logs in with a dialog in the session: answers the prompts of the device until its first prompt appears.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the first prompt was read; at once for a platform without a login description.</returns>
	/// <exception cref="DeviceConnectionException">Thrown when the device answered the credentials with the text that says it is still starting.</exception>
	/// <exception cref="DeviceAuthenticationException">Thrown when the device refused the credentials, asked for them again, has no password for the account, or closed the connection before the login was done.</exception>
	/// <exception cref="ArgumentException">Thrown when the user name of the connection is not one line of printable text; nothing was written.</exception>
	internal static async ValueTask DialogLoginAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (context.Descriptor.DialogLogin is not { } spec)
		{
			return;
		}

		if (context.Username is { } userName && !CommandText.IsSingleLine(userName))
		{
			throw new ArgumentException(USER_NAME_NOT_ONE_LINE_MESSAGE, nameof(context));
		}

		bool loggedIn;
		try
		{
			loggedIn = await new DialogLoginRun(context, spec).RunAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is (DeviceReadException or DeviceConnectionException) and not (DeviceAuthenticationException or DeviceOutputLimitExceededException))
		{
			// The channel closed under the login (a read found it closed, or a write failed): the caller gets the one kind of failure a login has. Too much output is a failure of its own and keeps its type.
			throw new DeviceAuthenticationException(DEVICE_CLOSED_MESSAGE, ex);
		}

		// Thrown outside the dialog, whose channel failures are failed logins.
		if (!loggedIn)
		{
			throw StartingUp();
		}
	}

	/// <summary>What a match of a login read means.</summary>
	private enum LoginStep
	{
		/// <summary>The prompt of the platform: the login is done.</summary>
		Prompt,

		/// <summary>The prompt for the user name.</summary>
		UserName,

		/// <summary>The prompt for the password.</summary>
		Password,

		/// <summary>A question of the platform or of the login description.</summary>
		Question,

		/// <summary>A refusal of the credentials.</summary>
		Refusal,

		/// <summary>The message of a device that has no password for the account.</summary>
		NoPassword,

		/// <summary>The text of a device that is still starting.</summary>
		StartingUp,
	}

	/// <summary>The state of one login.</summary>
	/// <remarks>
	/// <para>
	/// <b>Waking a silent device.</b> Some devices print nothing more until a key is pressed, or ask in words the description does not know, so the login presses Enter after each whole read timeout in which the
	/// channel was silent. A device that answers within the read timeout is never sent the key. No credential is typed for it: only a prompt that is recognized gets one.
	/// </para>
	/// </remarks>
	/// <param name="context">The context of the session.</param>
	/// <param name="spec">The description of the login.</param>
	private sealed class DialogLoginRun(DriverContext context, DialogLoginSpec spec)
	{
		private readonly List<StartupQuestion> _questions = [.. spec.Questions, .. context.Descriptor.Prompt.StartupQuestions];

		private bool _userNameTyped;

		private bool _passwordTyped;

		// The last answer was the user name, so a prompt for the password is the answer of the device to it.
		private bool _passwordDue;

		// How much unmatched text the last read that ran out of time left, or zero after a match: a read that runs out of time with the same amount saw nothing arrive.
		private int _heldLength;

		/// <summary>Runs the login.</summary>
		/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
		/// <returns>A task that returns <see langword="true"/> at the first prompt, and <see langword="false"/> when the device says that it is still starting.</returns>
		internal async ValueTask<bool> RunAsync(CancellationToken cancellationToken)
		{
			while (true)
			{
				Dictionary<ReadPattern, (LoginStep Step, StartupQuestion? Question)> meanings = new(ReferenceEqualityComparer.Instance);
				DriverRead request = Request(meanings);
				DriverReadResult read = await context.ReadUntilAsync(request, cancellationToken).ConfigureAwait(false);
				RequireComplete(context, read);

				if (read.TimedOut)
				{
					await WakeWhenSilentAsync(read.Text.Length, cancellationToken).ConfigureAwait(false);
					continue;
				}

				// The prompt of the platform is the one pattern the engine adds itself, so it is the match that has no meaning in the table.
				(LoginStep Step, StartupQuestion? Question) meaning = read.Matched is { } matched && meanings.TryGetValue(matched, out (LoginStep, StartupQuestion?) known) ? known : (LoginStep.Prompt, null);
				LoginStep step = meaning.Step;
				StartupQuestion? question = meaning.Question;

				// A question can end in the words of a prompt for the password (a device that asks to change it); the question comes first.
				if (step is LoginStep.UserName or LoginStep.Password && PendingQuestionAt(read.Text) is { } hidden)
				{
					step = LoginStep.Question;
					question = hidden;
				}

				_heldLength = 0;
				if (step is LoginStep.Prompt or LoginStep.StartingUp)
				{
					return step == LoginStep.Prompt;
				}

				await ActAsync(step, question, cancellationToken).ConfigureAwait(false);
			}
		}

		// The read that waits for whatever the device asks next. Of two matches at one place the first pattern listed wins, so the questions come first.
		private DriverRead Request(Dictionary<ReadPattern, (LoginStep Step, StartupQuestion? Question)> meanings)
		{
			List<ReadPattern> patterns =
			[
				.. _questions.Select(question => Add(meanings, question.Pattern, question.Options, ReadPatternRole.Expect, LoginStep.Question, question)),
			];

			if (spec.NoPasswordPattern is { } noPassword)
			{
				patterns.Add(Add(meanings, noPassword, RegexOptions.IgnoreCase, ReadPatternRole.Refusal, LoginStep.NoPassword, question: null));
			}

			// Before a credential was typed there is nothing to refuse, and a banner may use the same words.
			if (_userNameTyped || _passwordTyped)
			{
				patterns.AddRange(spec.RefusalPatterns.Select(refusal => Add(meanings, refusal, RegexOptions.IgnoreCase, ReadPatternRole.Refusal, LoginStep.Refusal, question: null)));
				if (context.Descriptor.Prompt is { StartingUpPattern: { } startingUp } prompts)
				{
					patterns.Add(Add(meanings, startingUp, prompts.StartingUpPatternOptions, ReadPatternRole.Refusal, LoginStep.StartingUp, question: null));
				}
			}

			patterns.Add(Add(meanings, spec.UserNamePattern, RegexOptions.IgnoreCase, ReadPatternRole.Expect, LoginStep.UserName, question: null));

			// A device that was just given the user name prints nothing more until it has the password, so that prompt needs no quiet window.
			patterns.Add(Add(meanings, spec.PasswordPattern, RegexOptions.IgnoreCase, ReadPatternRole.Expect, LoginStep.Password, question: null, _passwordDue ? TimeSpan.Zero : null));

			if (spec.PromptPattern is { } prompt)
			{
				patterns.Add(Add(meanings, prompt, RegexOptions.IgnoreCase, ReadPatternRole.Prompt, LoginStep.Prompt, question: null));
			}

			return new DriverRead
			{
				Patterns = patterns,
				EndsAtPrompt = spec.PromptPattern is null,
				Settle = context.Descriptor.Timing.SetupSettle,
				ThrowOnTimeout = false,
			};
		}

		private static ReadPattern Add(Dictionary<ReadPattern, (LoginStep Step, StartupQuestion? Question)> meanings, string pattern, RegexOptions options, ReadPatternRole role, LoginStep step, StartupQuestion? question, TimeSpan? settle = null)
		{
			ReadPattern entry = new() { Pattern = pattern, Options = options, Role = role, Settle = settle };
			meanings.Add(entry, (step, question));
			return entry;
		}

		private StartupQuestion? PendingQuestionAt(string text) =>
			_questions.Find(pending => context.Pattern(pending.Pattern, pending.Options).IsMatch(text));

		// Answers what the device asked, or fails the login. A credential counts as typed before it is written, so no failure of a write leads to a second attempt.
		private async ValueTask ActAsync(LoginStep step, StartupQuestion? question, CancellationToken cancellationToken)
		{
			switch (step)
			{
				case LoginStep.Question when question is not null:
					_ = _questions.Remove(question);
					_passwordDue = false;
					await context.WriteLineAsync(question.Answer, cancellationToken).ConfigureAwait(false);
					break;

				case LoginStep.UserName:
					if (_userNameTyped || _passwordTyped)
					{
						throw new DeviceAuthenticationException(CREDENTIALS_AGAIN_MESSAGE) { IsDeviceRefusal = true };
					}

					// Without a configured user name nothing is typed: an empty line would be an attempt of its own.
					if (context.Username is { } userName)
					{
						_userNameTyped = true;
						_passwordDue = true;
						await TypeUserNameAsync(userName, cancellationToken).ConfigureAwait(false);
					}

					break;

				case LoginStep.Password:
					if (_passwordTyped)
					{
						throw new DeviceAuthenticationException(CREDENTIALS_AGAIN_MESSAGE) { IsDeviceRefusal = true };
					}

					_passwordTyped = true;
					_passwordDue = false;
					if (spec.PasswordTerminator is { } terminator)
					{
						await context.WriteSecretAsync(DriverSecret.Password, terminator, cancellationToken).ConfigureAwait(false);
					}
					else
					{
						await context.WriteSecretAsync(DriverSecret.Password, cancellationToken).ConfigureAwait(false);
					}

					break;

				case LoginStep.Refusal:
					throw new DeviceAuthenticationException(CREDENTIALS_REFUSED_MESSAGE) { IsDeviceRefusal = true };

				default:
					// The one step left: the prompt ends the login before this method is called.
					throw new DeviceAuthenticationException(NO_PASSWORD_MESSAGE);
			}
		}

		// A line end at the end of the configured name would be a key of its own.
		private ValueTask TypeUserNameAsync(string userName, CancellationToken cancellationToken)
		{
			string name = userName.TrimEnd('\r', '\n');
			return spec.UserNameTerminator is { } terminator
				? context.WriteAsync(name + terminator, cancellationToken)
				: context.WriteLineAsync(name, cancellationToken);
		}

		// The held text is all that no match has taken yet, so an unchanged length means that nothing arrived during the whole read.
		private async ValueTask WakeWhenSilentAsync(int held, CancellationToken cancellationToken)
		{
			bool silent = held == _heldLength;
			_heldLength = held;
			if (silent)
			{
				await context.WriteAsync(WAKE_KEY, cancellationToken).ConfigureAwait(false);
			}
		}
	}
}
