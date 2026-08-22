// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using GoldBull.Workflow.Ui.History;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// Writes a <see cref="RunGraph"/> as an SVG document that stands on its own, drawn where <see cref="RunGraphDrawing"/>
/// places it on screen.
/// </summary>
/// <remarks>
/// <para>
/// The nodes on screen are HTML, so the document is built from the graph and its layout, not copied from the page. It
/// needs no style sheet, script or custom property of the page: it draws everything in the current colour of whatever
/// shows it, and states are written out, as on screen.
/// </para>
/// <para>
/// It holds the names, kinds and states of the nodes and no input, output or failure. Names are written as text, so
/// nothing in them becomes markup; a character XML cannot hold is replaced.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class RunGraphSvg
{
	// Where the two lines of a node are written, from its top left corner.
	private const int TEXT_X = 12;
	private const int TITLE_Y = 23;
	private const int DETAIL_Y = 42;

	private const string CURRENT_COLOUR = "currentColor";
	private const string NONE = "none";

	private static readonly XNamespace _svg = "http://www.w3.org/2000/svg";

	/// <summary>Writes a graph.</summary>
	/// <param name="graph">The graph.</param>
	/// <param name="title">The name of the document, such as the workflow and the instance it shows.</param>
	/// <returns>The document, with its XML declaration.</returns>
	public static string Create(RunGraph graph, string title)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(title);

		RunGraphDrawing drawing = RunGraphDrawing.Create(graph);

		XElement document = new(
			_svg + "svg",
			new XAttribute("width", drawing.Width),
			new XAttribute("height", drawing.Height),
			new XAttribute("viewBox", string.Create(CultureInfo.InvariantCulture, $"0 0 {drawing.Width} {drawing.Height}")),
			new XAttribute("font-family", "sans-serif"),
			new XElement(_svg + "title", Clean(title)),
			new XElement(_svg + "desc", $"A line means \"{RunGraphEdge.LABEL}\". It does not mean that data passed between the two."),
			new XElement(_svg + "defs", Arrow()),
			drawing.Lines.Select(static line => new XElement(
				_svg + "path",
				new XAttribute("d", line.Data),
				new XAttribute("fill", NONE),
				new XAttribute("stroke", CURRENT_COLOUR),
				new XAttribute("marker-end", "url(#arrow)"))),
			drawing.Boxes.Select(Node));

		return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + document;
	}

	private static XElement Arrow() => new(
		_svg + "marker",
		new XAttribute("id", "arrow"),
		new XAttribute("viewBox", "0 0 8 8"),
		new XAttribute("refX", 7),
		new XAttribute("refY", 4),
		new XAttribute("markerWidth", 8),
		new XAttribute("markerHeight", 8),
		new XAttribute("orient", "auto"),
		new XElement(_svg + "path", new XAttribute("d", "M 0 0 L 8 4 L 0 8 z"), new XAttribute("fill", CURRENT_COLOUR)));

	// An svg of its own for each node, which cuts off a long name at the edge of its box and still holds all of it.
	private static XElement Node(RunGraphBox box) => new(
		_svg + "svg",
		new XAttribute("x", box.X),
		new XAttribute("y", box.Y),
		new XAttribute("width", RunGraphLayout.NODE_WIDTH),
		new XAttribute("height", RunGraphLayout.NODE_HEIGHT),
		new XElement(_svg + "title", Clean(RunGraphText.AccessibleName(box.Node))),
		new XElement(
			_svg + "rect",
			new XAttribute("x", 0.5),
			new XAttribute("y", 0.5),
			new XAttribute("width", RunGraphLayout.NODE_WIDTH - 1),
			new XAttribute("height", RunGraphLayout.NODE_HEIGHT - 1),
			new XAttribute("rx", 8),
			new XAttribute("fill", NONE),
			new XAttribute("stroke", CURRENT_COLOUR)),
		Line(TITLE_Y, 13, "600", RunGraphText.Title(box.Node)),
		Line(DETAIL_Y, 11, "400", RunGraphText.Detail(box.Node)));

	private static XElement Line(int y, int size, string weight, string text) => new(
		_svg + "text",
		new XAttribute("x", TEXT_X),
		new XAttribute("y", y),
		new XAttribute("font-size", size),
		new XAttribute("font-weight", weight),
		new XAttribute("fill", CURRENT_COLOUR),
		Clean(text));

	// XML holds no most control characters and no half of a surrogate pair, which a step name could.
	private static string Clean(string text)
	{
		StringBuilder clean = new(text.Length);

		for (int index = 0; index < text.Length; index++)
		{
			char current = text[index];

			if (XmlConvert.IsXmlChar(current))
			{
				clean.Append(current);
			}
			else if (index + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[index + 1], current))
			{
				clean.Append(current).Append(text[++index]);
			}
			else
			{
				clean.Append('�');
			}
		}

		return clean.ToString();
	}
}
