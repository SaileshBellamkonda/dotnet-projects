// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.CodeTools.Logging;

public sealed partial class GeneratorDiagnosticsTests
{
	private static Dictionary<string, DiagnosticCase> BuildCases()
	{
		Dictionary<string, DiagnosticCase> cases = new(StringComparer.Ordinal);

		void Add(string id, Scenario[] positives, Scenario nearMiss, bool inTranslationFile = false)
			=> cases.Add(id, new DiagnosticCase(id, positives, nearMiss, inTranslationFile));

		(string Path, string Text) valid = (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Name}.")));
		Scenario helloWithTranslation(params (string Path, string Text)[] files) => Cs(Hello("ILogger logger, string name"), files);

		// ---- Method shape ----
		Add(
			"GBLOG001",
			[Cs(Class(ATTR + "\npublic static void Hello(ILogger logger, string name) { }"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG002",
			[Cs(Class(ATTR + "\npublic static partial int Hello(ILogger logger, string name);"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG003",
			[
				Cs(Class(ATTR + "\npublic static partial void Hello(ILogger logger, string name) { }")),
				Cs(Class(ATTR + "\npublic static partial void Hello(ILogger logger, string name) => Console.Write(name);")),
			],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG004",
			[Cs(Class(ATTR + "\npublic static partial void _Hello(ILogger logger, string name);"))],
			Cs(Class(ATTR + "\npublic static partial void Hello_(ILogger logger, string name);")));

		Add(
			"GBLOG005",
			[Cs(Class(ATTR + "\npublic static partial void Hello<T>(ILogger logger, T name);"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG006",
			[
				Cs(LogSource.Wrap("public static class Log\n{\n" + ATTR + "\npublic static partial void Hello(ILogger logger, string name);\n}")),
				Cs(LogSource.Wrap("public partial interface ILog\n{\n" + ATTR + "\nstatic partial void Hello(ILogger logger, string name);\n}")),
				Cs(LogSource.Wrap("public class Outer\n{\npublic static partial class Log\n{\n" + ATTR + "\npublic static partial void Hello(ILogger logger, string name);\n}\n}")),
			],
			Cs(LogSource.Wrap("public partial class Outer\n{\npublic static partial class Log\n{\n" + ATTR + "\npublic static partial void Hello(ILogger logger, string name);\n}\n}")));

		Add(
			"GBLOG007",
			[
				Cs(Hello("ILogger logger, out int name")),
				Cs(Hello("ILogger logger, params int[] name")),
				Cs(Hello("ILogger logger, ReadOnlySpan<char> name")),
				Cs(Hello("ILogger logger, scoped in int name")),
				Cs(Class(ATTR + "\npublic static unsafe partial void Hello(ILogger logger, int* name);")),
				Cs(Class(ATTR + "\npublic static unsafe partial void Hello(ILogger logger, int*[] name);")),
				Cs(Class(ATTR + "\npublic static unsafe partial void Hello(ILogger logger, delegate*<int, void> name);")),
			],
			Cs(Hello("ILogger logger, ref int name")));

		Add(
			"GBLOG008",
			[Cs(Hello("ILogger logger, string _name"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG009",
			[
				Cs(Hello("string name")),
				Cs(Service(ATTR + "\npublic partial void Hello(string name);")),
				Cs(LogSource.Wrap("public abstract class Base\n{\nprivate readonly ILogger _logger;\nprotected Base(ILogger logger)\n{\n_logger = logger;\n}\n}\n\npublic sealed partial class Service : Base\n{\npublic Service(ILogger logger) : base(logger)\n{\n}\n\n" + ATTR + "\npublic partial void Hello(string name);\n}")),
			],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG010",
			[
				Cs(Service("private readonly ILogger _first;\nprivate readonly ILogger _second;\n\npublic Service(ILogger first, ILogger second)\n{\n_first = first;\n_second = second;\n}\n\n" + ATTR + "\npublic partial void Hello(string name);")),
				Cs(LogSource.Wrap("public sealed partial class Service(ILogger first, ILogger second)\n{\n" + ATTR + "\npublic partial void Hello(string name);\n}")),
			],
			Cs(LogSource.Wrap("public sealed partial class Service(ILogger primary)\n{\nprivate readonly ILogger _field = primary;\n\n" + ATTR + "\npublic partial void Hello(string name);\n}")));

		Add(
			"GBLOG011",
			[
				Cs(Hello("[LocalizedLoggerMessage(\"Hello {Name}.\")]", "ILogger logger, string name")),
				Cs(Hello("[LocalizedLoggerMessage]", "ILogger logger")),
			],
			Cs(Hello("[LocalizedLoggerMessage(\"Hello {Name}.\")]", "ILogger logger, LogLevel level, string name")));

		// ---- Templates ----
		Add(
			"GBLOG012",
			[Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name\")]", "ILogger logger, string name"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG013",
			[Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Missing}.\")]", "ILogger logger"))],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Missing}.\")]", "ILogger logger, string missing")));

		Add(
			"GBLOG014",
			[Cs(Hello("ILogger logger, string name, int extra"))],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name} {Extra}.\")]", "ILogger logger, string name, int extra")));

		Add(
			"GBLOG015",
			[
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Culture}.\")]", "ILogger logger, CultureInfo culture")),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Redactors}.\")]", "ILogger logger, IRedactorProvider redactors")),
			],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Other}.\")]", "ILogger logger, CultureInfo culture, CultureInfo other")));

		Add(
			"GBLOG016",
			[
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Error, \"Failed {Ex}.\")]", "ILogger logger, Exception ex")),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Logger}.\")]", "ILogger logger")),
				Cs(Hello("[LocalizedLoggerMessage(\"Hello {Level}.\")]", "ILogger logger, LogLevel level")),
			],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Error, \"Failed.\")]", "ILogger logger, Exception ex")));

		Add(
			"GBLOG017",
			[Cs(Class("[LocalizedLoggerMessage(1, LogLevel.Information, \"A.\")]\npublic static partial void A(ILogger logger);\n\n[LocalizedLoggerMessage(1, LogLevel.Information, \"B.\")]\npublic static partial void B(ILogger logger);"))],
			Cs(Class("[LocalizedLoggerMessage(1, LogLevel.Information, \"A.\")]\npublic static partial void A(ILogger logger);\n\n[LocalizedLoggerMessage(2, LogLevel.Information, \"B.\")]\npublic static partial void B(ILogger logger);")));

		Add(
			"GBLOG018",
			[Cs(Class("[LocalizedLoggerMessage(LogLevel.Information, \"A.\", EventName = \"Same\")]\npublic static partial void A(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"B.\", EventName = \"Same\")]\npublic static partial void B(ILogger logger);"))],
			Cs(Class("[LocalizedLoggerMessage(LogLevel.Information, \"A.\", EventName = \"One\")]\npublic static partial void A(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"B.\", EventName = \"Two\")]\npublic static partial void B(ILogger logger);")));

		// A compilation that is its own core library, so that DefaultInterpolatedStringHandler is simply not there. (Declaring the type
		// in source next to the framework's does not work: the compiler prefers the type of the core library, and finds it.)
		Add(
			"GBLOG019",
			[new Scenario([(SOURCE_PATH, MINIMAL_CORE_LIBRARY)], [], _ => false)],
			new Scenario([(SOURCE_PATH, MINIMAL_CORE_LIBRARY + "\n\nnamespace System.Runtime.CompilerServices\n{\n\tpublic ref struct DefaultInterpolatedStringHandler { }\n}")], [], _ => false));

		// ---- Translations ----
		Add(
			"GBLOG020",
			[
				helloWithTranslation((RESX_PATH, "<root><data")),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}."))), ("/src/Broken.resx", "<root><data")),
			],
			Cs(Hello("ILogger logger, string name"), ("/src/Broken.resx", "<root><data")),
			inTranslationFile: true);

		Add(
			"GBLOG022",
			[
				helloWithTranslation((RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Other}.")))),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}."))), (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Other}.")))),
			],
			helloWithTranslation(valid),
			inTranslationFile: true);

		Add(
			"GBLOG023",
			[
				helloWithTranslation((RESX_PATH, ResxText.Create(("Log.Hello", "Hallo.")))),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}."))), (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo.")))),
			],
			helloWithTranslation(valid),
			inTranslationFile: true);

		Add(
			"GBLOG024",
			[
				helloWithTranslation(("/src/LogMessages.deu-DE.resx", ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
				helloWithTranslation(("/src/Typo.zz.resx", ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
				helloWithTranslation(("/src/Messages.app.resx", ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
				helloWithTranslation(("/src/Messages.xx-YY.resx", ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
			],
			helloWithTranslation(("/src/Labels.zz.resx", ResxText.Create(("Button.Save", "Speichern")))),
			inTranslationFile: true);

		Add(
			"GBLOG025",
			[Cs(Class("[LocalizedLoggerMessage(LogLevel.Information, \"A.\")]\npublic static partial void Hello(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"B {Value}.\")]\npublic static partial void Hello(ILogger logger, int value);"))],
			Cs(Class("[LocalizedLoggerMessage(LogLevel.Information, \"A.\", ResourceKey = \"Log.Hello.A\")]\npublic static partial void Hello(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"B {Value}.\", ResourceKey = \"Log.Hello.B\")]\npublic static partial void Hello(ILogger logger, int value);")));

		Add(
			"GBLOG026",
			[
				helloWithTranslation((RESX_PATH, ResxText.Create(("Log.Hello", "Eins {Name}."), ("Log.Hello", "Zwei {Name}.")))),
				helloWithTranslation(("/src/LogMessages.de.resx", ResxText.Create(("Log.Hello", "Eins {Name}."))), ("/src/more/Other.de.resx", ResxText.Create(("Log.Hello", "Zwei {Name}.")))),
				Cs(PendingHello("ILogger logger, string name"), ("/src/A/Texts.resx", ResxText.Create(("Log.Hello", "One {Name}."))), ("/src/B/More.resx", ResxText.Create(("Log.Hello", "Two {Name}.")))),
			],
			helloWithTranslation(valid, ("/src/UI.de.resx", ResxText.Create(("Button.Save", "Speichern"))), ("/src/more/UI2.de.resx", ResxText.Create(("Button.Save", "Sichern")))),
			inTranslationFile: true);

		Add(
			"GBLOG027",
			[
				helloWithTranslation((RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Name")))),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name")))),
			],
			helloWithTranslation(valid),
			inTranslationFile: true);

		Add(
			"GBLOG028",
			[
				Cs(PendingHello("ILogger logger, string name")),
				Cs(Hello("[LocalizedLoggerMessage(Level = LogLevel.Information, EventId = 3)]", "ILogger logger, string name")),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Other.Key", "Hello {Name}.")))),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, ResourceKey = \"Custom.Key\")]", "ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}.")))),
				Cs(PendingHello("ILogger logger, string name"), (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
			],
			Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}.")))));

		// ---- Classification ----
		Add(
			"GBLOG030",
			[Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name);")))],
			Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name, IRedactorProvider? redactors);"))));

		Add(
			"GBLOG031",
			[Cs(WithAttributes(ServiceBody("private readonly ILogger _logger;\nprivate readonly IRedactorProvider _first;\nprivate readonly IRedactorProvider _second;\n\npublic Service(ILogger logger, IRedactorProvider first, IRedactorProvider second)\n{\n_logger = logger;\n_first = first;\n_second = second;\n}\n\n" + ATTR + "\npublic partial void Hello([Secret] string name);")))],
			Cs(WithAttributes(ServiceBody("private readonly ILogger _logger;\nprivate readonly IRedactorProvider _redactors;\n\npublic Service(ILogger logger, IRedactorProvider redactors)\n{\n_logger = logger;\n_redactors = redactors;\n}\n\n" + ATTR + "\npublic partial void Hello([Secret] string name);"))));

		Add(
			"GBLOG032",
			[Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] Exception ex, string name, IRedactorProvider? redactors);")))],
			Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, Exception ex, [Secret] string name, IRedactorProvider? redactors);"))));

		Add(
			"GBLOG033",
			[Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Named(Extra = 1)] string name, IRedactorProvider? redactors);")))],
			Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name, IRedactorProvider? redactors);"))));

		Add(
			"GBLOG034",
			[Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name:N2}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name, IRedactorProvider? redactors);")))],
			Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name, IRedactorProvider? redactors);"))));

		Add(
			"GBLOG035",
			[
				Cs(LogSource.Wrap("public sealed partial class Service(ILogger logger)\n{\nprivate readonly object logger = logger;\n\n" + ATTR + "\npublic partial void Hello(string name);\n}")),
				Cs(LogSource.Wrap("public sealed partial class Service(ILogger logger)\n{\n[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name} on {Logger}.\")]\npublic partial void Hello(string name, string logger);\n}")),
			],
			Cs(LogSource.Wrap("public sealed partial class Service(ILogger logger)\n{\n" + ATTR + "\npublic partial void Hello(string name);\n}")));

		// The attribute is declared in the source itself and the compilation has no logging assemblies at all, so ILogger is simply missing.
		Add(
			"GBLOG036",
			[new Scenario([(SOURCE_PATH, OWN_ATTRIBUTE_WITHOUT_LOGGING)], [], WithoutLoggingAssemblies)],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG037",
			[new Scenario([(SOURCE_PATH, Hello("ILogger logger, string name"))], [], null, LanguageVersion.CSharp8)],
			new Scenario([(SOURCE_PATH, Hello("ILogger logger, string name"))], [], null, LanguageVersion.CSharp9));

		Add(
			"GBLOG038",
			[
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"ERROR: Hello {Name}.\")]", "ILogger logger, string name")),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"info: Hello {Name}.\")]", "ILogger logger, string name")),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Warning: Hello {Name}.\")]", "ILogger logger, string name")),
			],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Error code {Name}.\")]", "ILogger logger, string name")));

		Add(
			"GBLOG039",
			[
				Cs(LogSource.Wrap("public sealed class Plain { }\n" + ClassBody(ATTR + "\npublic static partial void Hello(ILogger logger, Plain name);"))),
				Cs(LogSource.Wrap("public struct PlainStruct { }\n" + ClassBody(ATTR + "\npublic static partial void Hello(ILogger logger, PlainStruct? name);"))),
				Cs(LogSource.Wrap(ClassBody(ATTR + "\npublic static partial void Hello(ILogger logger, Action name);"))),
			],
			Cs(LogSource.Wrap("public sealed class Named { public override string ToString() => \"named\"; }\n" + ClassBody(ATTR + "\npublic static partial void Hello(ILogger logger, Named name);"))));

		return cases;
	}
}
