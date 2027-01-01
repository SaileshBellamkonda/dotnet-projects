// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Sample.Polymorphism;

FloorPlan? plan = Read("floor-plan.lode");
if (plan is null)
{
	return 1;
}

foreach (Shape shape in plan.Shapes)
{
	Console.WriteLine(Describe(shape));
}

// Stable mode (the default) writes every tag. Minimal mode leaves out the tag of the default type.
foreach (WriterMode mode in new[] { WriterMode.Stable, WriterMode.Minimal })
{
	Console.WriteLine($"== written in {mode} mode");
	PlanContext context = new(new LodeSerializerOptions { WriterMode = mode });
	Console.Write(Encoding.UTF8.GetString(LodeSerializer.Serialize(plan, context)));
}

// A tag that the registry does not hold selects no type.
Heading("unknown-tag.lode");
_ = Read("unknown-tag.lode");
return 0;

static void Heading(string title) => Console.WriteLine($"== {title}");

static FloorPlan? Read(string name)
{
	byte[] text = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, name));
	LodeDeserializeResult<FloorPlan> result = LodeSerializer.Deserialize<FloorPlan>(text, new PlanContext(new LodeSerializerOptions()), name);
	foreach (LodeDiagnostic diagnostic in result.Diagnostics)
	{
		Console.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"{diagnostic.Source}:{diagnostic.Line}:{diagnostic.Column} {diagnostic.Code} {diagnostic.Message}"));
	}

	return result.Value;
}

static string Describe(Shape shape) => shape switch
{
	Circle circle => string.Create(CultureInfo.InvariantCulture, $"circle with radius {circle.R}"),
	Rectangle rectangle => string.Create(CultureInfo.InvariantCulture, $"rectangle {rectangle.W} by {rectangle.H}"),
	Square square => string.Create(CultureInfo.InvariantCulture, $"square with side {square.Side}"),
	Nothing => "nothing",
	_ => throw new InvalidOperationException("The registry holds no other shape."),
};
