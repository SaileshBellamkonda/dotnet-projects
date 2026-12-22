// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath;
using GoldBull.Json.Logic;
using GoldBull.Json.Patch;
using GoldBull.Json.Pointer;

namespace GoldBull.Json;

/// <summary>
/// Gives each entry point a document 100,000 levels deep and a number with a huge exponent. A call may succeed or fail with the
/// exception type of its own feature; it may not exhaust the stack or let another exception through.
/// </summary>
/// <remarks>
/// <para>
/// The documents are built in code, and no result is written out or compared, because the library calls that do so recurse.
/// </para>
/// <para>
/// A few calls take time that grows with the square of the depth. They get a shallower document on a thread with a small
/// stack, where recursion over that document would still exhaust it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostileEntryPointTests
{
	private const int DEPTH = 100_000;
	private const string HUGE = "1e99999999999999999";
	private const int SHALLOWER = 20_000;
	private const int SMALL_STACK = 256 * 1024;

	private static readonly JsonLogicEngine _logic = new(options: new() { EnableExtensions = true });
	private static readonly JmesPathEngine _jmesPath = new();
	private static readonly JmesPathEngine _deepJmesPath = new(options: new() { MaxDocumentDepth = int.MaxValue });
	private static readonly JsonPatchOptions _deepPatch = new() { MaxDocumentDepth = int.MaxValue };

	private static JsonNode Huge()
		=> JsonNode.Parse(HUGE)!;

	// Arrays or objects around one value, built from the inside so that no step walks what is already there.
	private static JsonNode Deep(bool objects, JsonNode? leaf = null, int depth = DEPTH)
	{
		JsonNode node = leaf ?? JsonValue.Create(1);
		for (int level = 0; level < depth; level++)
		{
			node = objects ? new JsonObject { ["a"] = node } : new JsonArray(node);
		}

		return node;
	}

	// {"d": deep, "e": the same shape again, "h": huge}
	private static JsonObject Document(bool objects, int depth = DEPTH)
		=> new() { ["d"] = Deep(objects, depth: depth), ["e"] = Deep(objects, depth: depth), ["h"] = Huge() };

	// Runs where a recursion 20,000 levels deep does not fit, and hands a failure back to the test.
	private static void OnSmallStack(Action action)
	{
		Exception? failure = null;
		Thread thread = new(() => failure = Record.Exception(action), SMALL_STACK);

		thread.Start();
		thread.Join();
		Assert.Null(failure);
	}

	private static void Survives<TException>(Action action)
		where TException : Exception
	{
		Exception? failure = Record.Exception(action);

		if (failure is not null)
		{
			Assert.IsType<TException>(failure);
		}
	}

	#region JSON Pointer

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Pointer_ShouldSurvive(bool objects)
	{
		JsonNode deep = Deep(objects);
		string step = objects ? "/a" : "/0";
		// A pointer text has a length limit, so the longest pointer reaches a few thousand levels down.
		string text = string.Concat(Enumerable.Repeat(step, JsonPointer.MaxLength / step.Length));
		JsonPointer all = JsonPointer.Parse(text);

		Survives<JsonPointerException>(() => _ = JsonPointer.Parse(string.Concat(Enumerable.Repeat(step, DEPTH))));

		Survives<JsonPointerException>(() => _ = all.TryGet(deep, out _));
		Survives<JsonPointerException>(() => _ = all.Get(deep));
		Survives<JsonPointerException>(() => _ = all.TrySet(deep, Huge()));
		Survives<JsonPointerException>(() => _ = all.TryRemove(deep));
		Survives<JsonPointerException>(() => _ = all.ToString() + all.ToUriFragment() + all.GetHashCode());
		Survives<JsonPointerException>(() => _ = JsonPointer.Parse("/" + HUGE).TryGet(deep, out _));
		Survives<JsonPointerException>(() => _ = JsonPointer.Parse(text + "~"));
	}

	#endregion

	#region JSON Patch and Merge Patch

	public static TheoryData<string> PatchOperations => new("add", "replace", "test");

	[Theory]
	[MemberData(nameof(PatchOperations))]
	public void Patch_WithADeepValue_ShouldSurvive(string operation)
	{
		foreach (bool objects in (bool[])[false, true])
		{
			foreach (JsonPatchOptions? options in (JsonPatchOptions?[])[null, _deepPatch])
			{
				JsonArray Operations() => new(new JsonObject { ["op"] = operation, ["path"] = "/d", ["value"] = Deep(objects) });

				Survives<JsonPatchException>(() => _ = JsonPatch.Parse(Operations(), options).Apply(Document(objects), options));
				Survives<JsonPatchException>(() => _ = JsonPatch.TryParse(Operations(), out _, out _, options));
				Survives<JsonPatchException>(() => _ = JsonPatch.Parse(Operations(), options).ToJsonArray());
			}
		}
	}

	[Theory]
	[InlineData("""[{"op":"copy","from":"/d","path":"/c"}]""")]
	[InlineData("""[{"op":"move","from":"/d","path":"/c"}]""")]
	[InlineData("""[{"op":"remove","path":"/d"}]""")]
	[InlineData("""[{"op":"add","path":"/h","value":1e99999999999999999}]""")]
	[InlineData("""[{"op":"test","path":"/h","value":1e99999999999999999}]""")]
	[InlineData("""[{"op":"test","path":"/h","value":1}]""")]
	public void Patch_OfADeepDocument_ShouldSurvive(string json)
	{
		JsonPatch patch = JsonPatch.Parse(json);
		foreach (bool objects in (bool[])[false, true])
		{
			foreach (JsonPatchOptions? options in (JsonPatchOptions?[])[null, _deepPatch])
			{
				Survives<JsonPatchException>(() => _ = patch.Apply(Document(objects), options));
				Survives<JsonPatchException>(() => _ = patch.TryApply(Document(objects), out _, out _, options));
			}
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void PatchDiff_ShouldSurvive(bool objects)
	{
		foreach (JsonPatchOptions? options in (JsonPatchOptions?[])[null, _deepPatch])
		{
			Survives<JsonPatchException>(() => _ = JsonPatch.CreateDiff(Deep(objects), Deep(objects), options));
			Survives<JsonPatchException>(() => _ = JsonPatch.CreateDiff(Deep(objects), Deep(objects, Huge()), options));
			Survives<JsonPatchException>(() => _ = JsonPatch.CreateDiff(null, Deep(objects), options));
			Survives<JsonPatchException>(() => _ = JsonPatch.CreateDiff(Huge(), JsonValue.Create(1), options));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void MergePatch_ShouldSurvive(bool objects)
	{
		foreach (JsonPatchOptions? options in (JsonPatchOptions?[])[null, _deepPatch])
		{
			Survives<JsonPatchException>(() => _ = JsonMergePatch.Parse(Deep(objects), options).Apply(Deep(objects), options));
			Survives<JsonPatchException>(() => _ = JsonMergePatch.Parse(Deep(objects), options).ToJsonNode());
			Survives<JsonPatchException>(() => _ = JsonMergePatch.Parse(Huge(), options).Apply(Deep(objects), options));
			Survives<JsonPatchException>(() => _ = JsonMergePatch.CreateDiff(Huge(), JsonValue.Create(1), options));
		}

		// The comparison of two objects walks up to the root at every level.
		OnSmallStack(() =>
		{
			JsonNode Shallower(JsonNode? leaf = null) => Deep(objects, leaf, SHALLOWER);

			foreach (JsonPatchOptions? options in (JsonPatchOptions?[])[null, _deepPatch])
			{
				Survives<JsonPatchException>(() => _ = JsonMergePatch.CreateDiff(Shallower(), Shallower(Huge()), options));
				Survives<JsonPatchException>(() => _ = JsonMergePatch.TryCreateDiff(Shallower(), Shallower(), out _, out _, options));
			}
		});
	}

	#endregion

	#region Typed results and analysis

	[Theory]
	[InlineData("@")]
	[InlineData("d")]
	[InlineData("h")]
	public void JmesPathTypedResults_ShouldSurvive(string text)
	{
		foreach (bool objects in (bool[])[false, true])
		{
			JmesPathExpression expression = _jmesPath.Parse(text);
			JsonObject document = Document(objects);

			Survives<JmesPathException>(() => _ = expression.TryEvaluateString(document, out _));
			Survives<JmesPathException>(() => _ = expression.TryEvaluateBoolean(document, out _));
			Survives<JmesPathException>(() => _ = expression.TryEvaluateInt32(document, out _));
			Survives<JmesPathException>(() => _ = expression.TryEvaluateInt64(document, out _));
			Survives<JmesPathException>(() => _ = expression.TryEvaluateDouble(document, out _));
			Survives<JmesPathException>(() => _ = expression.TryEvaluateDecimal(document, out _));
		}
	}

	[Theory]
	[InlineData("""{"var":""}""")]
	[InlineData("""{"var":"d"}""")]
	[InlineData("""{"var":"h"}""")]
	public void LogicTypedResults_ShouldSurvive(string json)
	{
		JsonLogicRule rule = _logic.Parse(json);
		foreach (bool objects in (bool[])[false, true])
		{
			JsonObject document = Document(objects);

			Survives<JsonLogicException>(() => _ = rule.TryEvaluateString(document, out _));
			Survives<JsonLogicException>(() => _ = rule.TryEvaluateBoolean(document, out _));
			Survives<JsonLogicException>(() => _ = rule.TryEvaluateInt32(document, out _));
			Survives<JsonLogicException>(() => _ = rule.TryEvaluateInt64(document, out _));
			Survives<JsonLogicException>(() => _ = rule.TryEvaluateDouble(document, out _));
			Survives<JsonLogicException>(() => _ = rule.TryEvaluateDecimal(document, out _));
		}
	}

	[Theory]
	[InlineData("!", "")]
	[InlineData("abs(", ")")]
	[InlineData("[", "]")]
	[InlineData("a.", "")]
	public void Analysis_OfAVeryDeepExpression_ShouldSurvive(string opening, string closing)
	{
		string text = string.Concat(Enumerable.Repeat(opening, DEPTH)) + "a" + string.Concat(Enumerable.Repeat(closing, DEPTH));
		JmesPathEngine unbounded = new(options: new() { MaxExpressionLength = int.MaxValue, MaxDepth = int.MaxValue });

		Survives<JmesPathException>(() => _ = _jmesPath.Parse(text).Analysis);
		Survives<JmesPathException>(() => _ = unbounded.Parse(text).Analysis);
		Survives<JmesPathException>(() => _ = _jmesPath.Parse("`" + HUGE + "`").Analysis);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RuleAnalysis_OfAVeryDeepRule_ShouldSurvive(bool objects)
	{
		Survives<JsonLogicException>(() => _ = _logic.Parse(Deep(objects)).Variables);
		Survives<JsonLogicException>(() => _ = _logic.Parse(new JsonObject { ["val"] = Deep(objects) }).Operators);
	}

	#endregion

	// A raised depth limit lets the document past the check, and reading it must still not recurse on its depth.
	[Fact]
	public void JmesPath_WithARaisedDocumentDepth_ShouldSurvive()
	{
		JmesPathExpression expression = _deepJmesPath.Parse("@");
		void Read(bool objects, int depth)
			=> Survives<JmesPathException>(() => _ = expression.Evaluate(Deep(objects, Huge(), depth)));

		// One loop reads both shapes, and each full depth costs seconds in JsonDocument.Parse.
		Read(objects: false, DEPTH);
		OnSmallStack(() => Read(objects: true, SHALLOWER));
	}

	#region Arguments of custom functions and operators, and the other ways in

	// Takes a value and an expression, and reads both, then runs the expression against a deep node of its own.
	private sealed class ReadingFunction(bool objects, int depth) : IJmesPathFunction
	{
		public string Name => "reads";

		public int MinArguments => 2;

		public int MaxArguments => 2;

		public JsonNode? Evaluate(JmesPathArguments arguments)
		{
			_ = arguments[0];
			return arguments.Apply(1, Deep(objects, depth: depth));
		}
	}

	// Reads its data and its argument, then evaluates the argument against a deep node of its own.
	private sealed class ReadingOperator(bool objects) : IJsonLogicOperator
	{
		public string Name => "reads";

		public bool ReadsData => true;

		public JsonNode? Evaluate(JsonLogicArguments arguments)
		{
			_ = arguments.Data;
			_ = arguments[0];
			return arguments.Evaluate(0, Deep(objects));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ArgumentsOfCustomCode_ShouldSurvive(bool objects)
	{
		void Read(int limit, int depth)
		{
			JmesPathEngine engine = new([new ReadingFunction(objects, depth)], new() { MaxDocumentDepth = limit });
			Survives<JmesPathException>(() => _ = engine.Parse("reads(d, &@)").Evaluate(Document(objects, depth)));
			Survives<JmesPathException>(() => _ = engine.Parse("reads(h, &@)").Evaluate((JsonNode?)null));
		}

		Read(limit: 64, DEPTH);
		// Under a raised limit every node is read through JsonDocument.Parse, which searches back at each closing bracket.
		OnSmallStack(() => Read(limit: int.MaxValue, SHALLOWER));

		JsonLogicEngine logic = new([new ReadingOperator(objects)]);
		Survives<JsonLogicException>(() => _ = logic.Parse("""{"reads":[{"var":""}]}""").Evaluate(Document(objects)));
		Survives<JsonLogicException>(() => _ = logic.Parse("""{"reads":[{"var":""}]}""").Evaluate());
	}

	[Theory]
	[InlineData("[", "]")]
	[InlineData("{\"a\":", "}")]
	public void JmesPathElementAndText_ShouldSurvive(string opening, string closing)
	{
		string Nested(int depth)
			=> string.Concat(Enumerable.Repeat(opening, depth)) + HUGE + string.Concat(Enumerable.Repeat(closing, depth));

		// Text nested past the limit is refused while it is read, as a JsonException.
		_ = Assert.ThrowsAny<JsonException>(() => _jmesPath.Parse("@").EvaluateJson(Nested(DEPTH)));

		// JsonDocument.Parse searches back at each closing bracket, so a deeper text is only slower to set up and to read.
		OnSmallStack(() =>
		{
			string json = Nested(SHALLOWER);
			using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = SHALLOWER + 1 });

			foreach (JmesPathEngine engine in (JmesPathEngine[])[_jmesPath, _deepJmesPath])
			{
				JmesPathExpression expression = engine.Parse("@");
				Survives<JmesPathException>(() => _ = expression.Evaluate(document.RootElement));
			}

			Survives<JmesPathException>(() => _ = _deepJmesPath.Parse("@").EvaluateJson(json));
		});
	}

	[Fact]
	public void TryParse_ShouldSurvive()
	{
		string text = new string('!', DEPTH) + "a";

		Survives<JmesPathException>(() => _ = _jmesPath.TryParse(text, out _, out _));
		Survives<JsonLogicException>(() => _ = _logic.TryParse(Deep(objects: false), out _, out _));
		Survives<JsonLogicException>(() => _ = _logic.TryParse(new JsonObject { ["!"] = Deep(objects: true) }, out _, out _));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void JsonLogicShortcutsAndIsMatch_ShouldSurvive(bool objects)
	{
		JsonObject identity = new() { ["var"] = string.Empty };

		Survives<JsonLogicException>(() => _ = JsonLogic.Apply(identity, Deep(objects)));
		Survives<JsonLogicException>(() => _ = JsonLogic.Apply(new JsonObject { ["!"] = Deep(objects) }));
		Survives<JsonLogicException>(() => _ = JsonLogic.Parse(Deep(objects)));
		Survives<JsonLogicException>(() => _ = JsonLogic.Parse(identity).IsMatch(Deep(objects)));
		Survives<JsonLogicException>(() => _ = JsonLogic.Parse(identity).IsMatch(Huge()));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void PatchOperations_ShouldSurvive(bool objects)
	{
		foreach (JsonPatchOptions? options in (JsonPatchOptions?[])[null, _deepPatch])
		{
			JsonArray operations = new(new JsonObject { ["op"] = "add", ["path"] = "/a", ["value"] = Deep(objects) });

			Survives<JsonPatchException>(() => _ = JsonPatch.Parse(operations, options).Operations[0].Value);
		}
	}

	[Fact]
	public void PointerFactories_ShouldSurvive()
	{
		string fragment = "#" + string.Concat(Enumerable.Repeat("/a", DEPTH));

		Survives<JsonPointerException>(() => _ = JsonPointer.ParseUriFragment(fragment));
		Survives<JsonPointerException>(() => _ = JsonPointer.Create(Enumerable.Repeat("a", DEPTH)));
		Survives<JsonPointerException>(() =>
		{
			JsonPointer pointer = JsonPointer.Parse(string.Empty);
			for (int level = 0; level < DEPTH; level++)
			{
				pointer = level % 2 == 0 ? pointer.Append("a") : pointer.Append(level);
			}
		});
	}

	#endregion

	#region New functions and operators

	[Theory]
	[InlineData("""{"val":"d"}""")]
	[InlineData("""{"val":["h"]}""")]
	[InlineData("""{"val":{"var":"d"}}""")]
	[InlineData("""{"val":[{"var":"h"}]}""")]
	[InlineData("""{"exists":["d","a","a"]}""")]
	[InlineData("""{"exists":{"var":"h"}}""")]
	[InlineData("""{"try":[{"throw":{"var":"d"}},{"val":"type"}]}""")]
	[InlineData("""{"try":[{"throw":{"var":"d"}},1]}""")]
	[InlineData("""{"throw":{"var":"d"}}""")]
	[InlineData("""{"throw":{"var":"h"}}""")]
	[InlineData("""{"try":[{"abs":{"var":"h"}},{"val":"type"}]}""")]
	[InlineData("""{"length":{"var":"d"}}""")]
	[InlineData("""{"length":{"var":"h"}}""")]
	[InlineData("""{"sort":[[{"var":"d"},{"var":"e"}]]}""")]
	[InlineData("""{"sort":[[{"var":"h"},1]]}""")]
	[InlineData("""{"sort":[[1,2],true,{"var":""}]}""")]
	[InlineData("""{"sort":[{"var":"d"},{"var":"h"}]}""")]
	[InlineData("""{"sort":[[1,2],false,{"abs":1e28}]}""")]
	[InlineData("""{"slice":[{"var":"d"},0]}""")]
	[InlineData("""{"slice":[[1,2],{"var":"h"}]}""")]
	[InlineData("""{"slice":[[1,2],0,{"var":"h"}]}""")]
	[InlineData("""{"slice":[[1,2],0,2,{"var":"h"}]}""")]
	[InlineData("""{"abs":{"var":"d"}}""")]
	[InlineData("""{"abs":{"var":"h"}}""")]
	[InlineData("""{"round":{"var":"h"}}""")]
	[InlineData("""{"round":[1,{"var":"h"}]}""")]
	[InlineData("""{"round":[1,{"var":"d"}]}""")]
	[InlineData("""{"ceil":{"var":"h"}}""")]
	[InlineData("""{"floor":{"var":"d"}}""")]
	public void LogicExtension_ShouldSurvive(string json)
	{
		JsonLogicRule rule = _logic.Parse(json);
		foreach (bool objects in (bool[])[false, true])
		{
			Survives<JsonLogicException>(() => _ = rule.Evaluate(Document(objects)));
		}
	}

	[Theory]
	[InlineData("round(h)")]
	[InlineData("round(`1`, h)")]
	[InlineData("round(d)")]
	[InlineData("pow(h, h)")]
	[InlineData("pow(`2`, h)")]
	[InlineData("sqrt(h)")]
	[InlineData("index_of(d, e)")]
	[InlineData("index_of([d], e)")]
	[InlineData("index_of([h], h)")]
	[InlineData("unique([d, e])")]
	[InlineData("unique([h, h])")]
	[InlineData("unique(d)")]
	[InlineData("chunk(d, `2`)")]
	[InlineData("chunk([d], h)")]
	[InlineData("range(`0`, h)")]
	[InlineData("range(h, h, h)")]
	[InlineData("pick(d, ['a'])")]
	[InlineData("pick(@, ['d'])")]
	[InlineData("omit(d, ['z'])")]
	[InlineData("omit(@, ['h'])")]
	[InlineData("flatten_deep(d)")]
	[InlineData("flatten_deep([d, e, h])")]
	public void JmesPathFunction_ShouldSurvive(string text)
	{
		foreach (bool objects in (bool[])[false, true])
		{
			Survives<JmesPathException>(() => _ = _jmesPath.Parse(text).Evaluate(Document(objects)));
		}
	}

	#endregion
}
