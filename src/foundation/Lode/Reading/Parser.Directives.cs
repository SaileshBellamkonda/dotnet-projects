// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;

namespace GoldBull.Lode.Reading;

/// <content>Directives and version rules.</content>
internal ref partial struct Parser
{
	/// <summary>The major version of the language that the reader reads.</summary>
	private const int MAJOR_VERSION = 1;

	/// <summary>The newest minor version that the reader reads.</summary>
	private const int MINOR_VERSION = 0;

	private static readonly SearchValues<byte> _hexDigits = SearchValues.Create("0123456789abcdefABCDEF"u8);

	private bool ReadDirectives()
	{
		List<string> seen = [];
		while (_token.Kind == TokenKind.Directive)
		{
			TextPosition start = _token.Start;
			string name = "%" + _lexer.GetText(_token);
			if (name is not ("%lode" or "%profile" or "%schema"))
			{
				return Fail(DiagnosticCodes.GBLD0220, start, name);
			}

			if (seen.Contains(name))
			{
				return Fail(DiagnosticCodes.GBLD0221, start, name);
			}

			if (name == "%lode" && seen.Count > 0)
			{
				return Fail(DiagnosticCodes.GBLD0223, start);
			}

			seen.Add(name);
			bool read = name switch
			{
				"%lode" => ReadVersion(),
				"%profile" => ReadProfile(start),
				_ => ReadSchema(start),
			};
			if (!read)
			{
				return false;
			}

			Advance();
			if (_token.Kind != TokenKind.EndOfInput && !_token.LineBreakBefore)
			{
				return Fail(DiagnosticCodes.GBLD0203, _token.Start);
			}
		}

		return true;
	}

	// An argument that is missing or wrong; an encoding error at its place wins.
	private bool InvalidArgument(string directive, TextPosition at)
	{
		_lexer.Next();
		return Fail(DiagnosticCodes.GBLD0224, at, directive);
	}

	private bool ReadVersion()
	{
		ReadOnlySpan<byte> word = _lexer.ReadDirectiveWord(out TextPosition at);
		if (word.Length > _limits.MaxNumberChars)
		{
			return Fail(DiagnosticCodes.GBLD0015, at, DiagnosticFactory.Text(_limits.MaxNumberChars));
		}

		int dot = word.IndexOf((byte)'.');
		ReadOnlySpan<byte> major = dot < 0 ? word : word[..dot];
		ReadOnlySpan<byte> minor = dot < 0 ? "0"u8 : word[(dot + 1)..];
		if (!IsVersionPart(major) || !IsVersionPart(minor))
		{
			return InvalidArgument("%lode", at);
		}

		string version = Encoding.ASCII.GetString(word);
		if (!major.SequenceEqual("1"u8))
		{
			return Fail(DiagnosticCodes.GBLD0226, at, version);
		}

		// A minor version too large for an int is newer all the same.
		int number = int.TryParse(minor, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ? parsed : int.MaxValue;
		Version = new Version(MAJOR_VERSION, number);
		if (number <= MINOR_VERSION)
		{
			return true;
		}

		if (!_options.Lenient)
		{
			return Fail(DiagnosticCodes.GBLD0225, at, version, "1.0");
		}

		_diagnostics.Add(_lexer.Report(DiagnosticCodes.GBLD0602, at, version));
		return true;
	}

	private static bool IsVersionPart(ReadOnlySpan<byte> part)
		=> !part.IsEmpty && part.IndexOfAnyExceptInRange((byte)'0', (byte)'9') < 0 && (part.Length == 1 || part[0] != '0');

	private bool ReadProfile(TextPosition start)
	{
		ReadOnlySpan<byte> word = _lexer.ReadDirectiveWord(out TextPosition at);
		if (word.SequenceEqual("data"u8))
		{
			Profile = LodeProfile.Data;
			_dataDirective = true;
			return true;
		}

		if (!word.SequenceEqual("full"u8))
		{
			return InvalidArgument("%profile", at);
		}

		Profile = LodeProfile.Full;
		return ReadsFullSyntax(out _) || Fail(DiagnosticCodes.GBLD0301, start, "%profile full");
	}

	private bool ReadSchema(TextPosition start)
	{
		if (_options.IgnoresSchema)
		{
			_diagnostics.Add(_lexer.Report(DiagnosticCodes.GBLD0515, start));
		}

		// The grammar asks for spaces or tabs before each argument, so a comment does not set one apart.
		TextPosition word = _lexer.Position;
		TextPosition at = _lexer.SkipBlanks();
		if (at.Offset == word.Offset)
		{
			return InvalidArgument("%schema", at);
		}

		Token reference = _lexer.Next();
		if (reference.Kind != TokenKind.QuotedString || reference.LineBreakBefore || reference.Start.Offset != at.Offset)
		{
			return Fail(DiagnosticCodes.GBLD0224, at, "%schema");
		}

		SchemaReference = _lexer.GetText(reference);
		SchemaReferenceAt = at;
		TextPosition end = _lexer.Position;
		ReadOnlySpan<byte> pin = _lexer.ReadDirectiveWord(out TextPosition pinAt);
		if (!pin.IsEmpty && pinAt.Offset == end.Offset)
		{
			return InvalidArgument("%schema", pinAt);
		}

		if (pin.IsEmpty)
		{
			return true;
		}

		if (pin.Length != 71 || !pin.StartsWith("sha256:"u8) || pin[7..].IndexOfAnyExcept(_hexDigits) >= 0)
		{
			return InvalidArgument("%schema", pinAt);
		}

		SchemaPin = Encoding.ASCII.GetString(pin[7..]);
		return true;
	}
}
