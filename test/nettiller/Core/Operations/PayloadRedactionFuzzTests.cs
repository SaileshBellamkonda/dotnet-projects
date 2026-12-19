// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental payload redaction

using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Mutates valid payloads that hold a registered secret, with fixed seeds, and verifies that the redactor never returns the secret and never throws.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PayloadRedactionFuzzTests
{
	private const string SECRET = "Zq9hunter2Xv";

	private const string XML = "<rpc xmlns=\"urn:x\" a=\"Zq9hunter2Xv\"><password>Zq9hunter2Xv</password><!-- Zq9hunter2Xv --><b><![CDATA[Zq9hunter2Xv]]></b><c>t &amp; Zq9hunter2Xv</c></rpc>";

	private const string JSON = """{"password":"Zq9hunter2Xv","a":[{"b":"x Zq9hunter2Xv","Zq9hunter2Xv":1}],"c":{"token":["Zq9hunter2Xv",2,true,null]}}""";

	private static readonly string[] _inserts =
	[
		"<", ">", "&", "\"", "'", "/", "{", "}", "[", "]", ",", ":", "\\", "\u0000", "\u0001", "\ud800", "<!--", "-->", "<![CDATA[", "]]>", "<a>", "</a>", "&#0;", "&x;",
		"<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///nonexistent\">]>", "\"password\":", "xmlns:p=\"urn:p\" ",
	];

	/// <summary>
	/// Verifies the two properties over truncated, spliced, nested and corrupted payloads of each format.
	/// </summary>
	[Theory]
	[InlineData(PayloadFormat.Xml, XML)]
	[InlineData(PayloadFormat.Json, JSON)]
	[InlineData(PayloadFormat.Text, XML)]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the mutations repeatable.")]
	public void MutatedPayloads_NeverShowTheSecret_AndNeverThrow(PayloadFormat format, string seed)
	{
		NameBasedPayloadRedactor redactor = new(new PayloadRedactionOptions(), new SecretMasker([SECRET]));
		PayloadRedactionContext context = new("fuzz", "get", IsRequest: false);

		for (int round = 0; round < 3000; round++)
		{
			Random random = new(round);
			string content = seed;
			for (int step = random.Next(1, 5); step > 0; step--)
			{
				int at = random.Next(content.Length + 1);
				content = random.Next(5) switch
				{
					0 => content[..at],
					1 => content[at..],
					2 => content.Insert(at, _inserts[random.Next(_inserts.Length)]),
					3 => content.Remove(at, Math.Min(random.Next(1, 8), content.Length - at)),
					_ => content.Insert(at, content[..random.Next(content.Length + 1)]),
				};
			}

			OperationPayload result = redactor.Redact(new OperationPayload(format, content), context);

			Assert.False(result.Content.Contains(SECRET, StringComparison.Ordinal), $"Round {round} showed the secret.");
		}
	}
}
