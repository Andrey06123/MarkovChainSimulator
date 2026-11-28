using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MarkovStudio.Visualization;

/// <summary>
/// Reusable WinForms control that renders a <see cref="MarkovGraph"/> with GDI+ and lets the user
/// interact with it.
/// </summary>
/// <remarks>
/// <para><b>Rendering.</b> States are circles (absorbing states get a double border, π₀ is shown
/// under the name), transitions are arrows whose thickness and opacity grow with probability,
/// opposite transitions are curved apart, and P(i → i) is a loop pointing away from the graph.</para>
/// <para><b>Interaction.</b> Click a node to select it (its outgoing edges turn blue, incoming
/// orange, the rest fade); drag nodes to move them; drag the background (or use the middle button)
/// to pan; mouse wheel zooms around the cursor; double-click the background to fit.
/// Keys: + / − zoom, 0 fits, Esc clears the selection.</para>
/// <para><b>Coordinates.</b> Nodes live in "world" coordinates. Painting applies the transform
/// screen = world × zoom + pan, so zoom and pan never modify the graph.</para>
/// <para>The control knows nothing about <c>MarkovChain</c>; it only draws the graph it is given.</para>
/// </remarks>
public sealed class MarkovGraphControl : Control
{
    public const float MinZoom = 0.15f;
    public const float MaxZoom = 4f;
    private const float WheelZoomFactor = 1.15f;
    private const float ButtonZoomFactor = 1.25f;
    private const float GridSpacing = 40f;

    private readonly GraphStyle _style = new();
    private readonly Dictionary<float, Font> _scaledNodeFonts = [];
    private readonly ToolTip _toolTip = new() { InitialDelay = 500, ReshowDelay = 200 };

    private MarkovGraph _graph = MarkovGraph.Empty;
    private GraphNode? _selected;
    private GraphNode? _hovered;

    private float _zoom = 1f;
    private PointF _pan;
    private bool _fitPending = true;

    /// <summary>
    /// True while the view is in "fit" mode: resizing re-fits the graph. Any manual zoom, pan or
    /// node drag ends fit mode so the user's view is never changed behind their back.
    /// </summary>
    private bool _fitOnResize = true;

    // Mouse interaction state
    private GraphNode? _draggedNode;
    private PointF _dragOffset;
    private bool _isPanning;
    private Point _lastMouse;

    public MarkovGraphControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        BackColor = _style.Background;
    }

    // ================================================================== public API

    /// <summary>Raised when the selected node changes (by click, keyboard or code).</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Raised when the zoom level changes.</summary>
    public event EventHandler? ZoomChanged;

    /// <summary>The graph being displayed. Selection is preserved by state id when it is replaced.</summary>
    public MarkovGraph Graph
    {
        get => _graph;
        set
        {
            _graph = value ?? MarkovGraph.Empty;
            _draggedNode = null;
            _hovered = _hovered is null ? null : _graph.FindNode(_hovered.StateId);

            var previousSelection = _selected;
            _selected = _selected is null ? null : _graph.FindNode(_selected.StateId);
            if (_graph.IsFreshLayout) _fitPending = _fitOnResize = true;
            TryApplyPendingFit();
            Invalidate();

            // Always notify: even when the same state stays selected its transitions may have changed.
            if (previousSelection is not null || _selected is not null)
                SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The selected node, or null.</summary>
    public GraphNode? SelectedNode => _selected;

    /// <summary>Whether probability labels are drawn next to the edges.</summary>
    public bool ShowProbabilities
    {
        get => _showProbabilities;
        set { _showProbabilities = value; Invalidate(); }
    }
    private bool _showProbabilities = true;

    /// <summary>Current zoom factor (1 = 100 %).</summary>
    public float Zoom => _zoom;

    /// <summary>Selects the node of a state (null clears the selection).</summary>
    public void SelectState(Guid? stateId)
    {
        var node = stateId is null ? null : _graph.FindNode(stateId.Value);
        if (ReferenceEquals(node, _selected)) return;
        _selected = node;
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ZoomIn() => ZoomAt(new Point(ClientSize.Width / 2, ClientSize.Height / 2), ButtonZoomFactor);

    public void ZoomOut() => ZoomAt(new Point(ClientSize.Width / 2, ClientSize.Height / 2), 1f / ButtonZoomFactor);

    /// <summary>Zooms and pans so that the whole graph (including loops and labels) is visible, and keeps it fitted on resize.</summary>
    public void ZoomToFit()
    {
        _fitPending = true;
        _fitOnResize = true;
        TryApplyPendingFit();
    }

    // ================================================================== coordinates

    private PointF ScreenToWorld(Point p) => new((p.X - _pan.X) / _zoom, (p.Y - _pan.Y) / _zoom);

    private void ZoomAt(Point screenPoint, float factor)
    {
        _fitOnResize = false;
        float newZoom = Math.Clamp(_zoom * factor, MinZoom, MaxZoom);
        if (Math.Abs(newZoom - _zoom) < 1e-6f) return;

        // Keep the world point under the cursor fixed: pan' = p − world × zoom'.
        var world = ScreenToWorld(screenPoint);
        _zoom = newZoom;
        _pan = new PointF(screenPoint.X - world.X * _zoom, screenPoint.Y - world.Y * _zoom);
        Invalidate();
        ZoomChanged?.Invoke(this, EventArgs.Empty);
    }

    private void TryApplyPendingFit()
    {
        if (!_fitPending || ClientSize.Width < 20 || ClientSize.Height < 20) return;
        _fitPending = false;

        if (_graph.Nodes.Count == 0)
        {
            _zoom = 1f;
            _pan = new PointF(ClientSize.Width / 2f, ClientSize.Height / 2f);
        }
        else
        {
            // Self-loops and labels extend up to ~3 radii beyond a node centre.
            var bounds = _graph.NodeBounds();
            bounds.Inflate(GraphNode.Radius * 3.2f, GraphNode.Radius * 3.2f);
            _zoom = Math.Clamp(Math.Min(ClientSize.Width / bounds.Width, ClientSize.Height / bounds.Height), MinZoom, 1.6f);
            var center = new PointF(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
            _pan = new PointF(ClientSize.Width / 2f - center.X * _zoom, ClientSize.Height / 2f - center.Y * _zoom);
        }
        Invalidate();
        ZoomChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (_fitOnResize) _fitPending = true;
        TryApplyPendingFit();
    }

    // ================================================================== painting

    private enum EdgeRole { Normal, Faded, Incoming, Outgoing }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        DrawBackgroundGrid(g);

        if (_graph.Nodes.Count == 0)
        {
            TextRenderer.DrawText(g, "No states to display.\nAdd states in the Editor tab.", Font, ClientRectangle,
                _style.HintText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var saved = g.Save();
        g.TranslateTransform(_pan.X, _pan.Y);
        g.ScaleTransform(_zoom, _zoom);

        var centroid = _graph.Centroid();
        var edges = _graph.Edges
            .Select(edge => (Edge: edge, Role: RoleOf(edge), Geometry: EdgeGeometry.Compute(edge, centroid)))
            .Where(x => x.Geometry is not null)
            .OrderBy(x => x.Role) // highlighted edges are painted last, i.e. on top
            .ToList();

        foreach (var (edge, role, geometry) in edges)
            DrawEdge(g, edge, role, geometry!.Value);

        foreach (var node in _graph.Nodes)
            DrawNode(g, node);

        if (_showProbabilities)
            foreach (var label in PlaceLabels(g, edges.Select(x => (x.Edge, x.Role, x.Geometry!.Value))))
                DrawEdgeLabel(g, label.Edge, label.Role, label.Box, label.Text);

        g.Restore(saved);
        DrawHint(g);
    }

    private EdgeRole RoleOf(GraphEdge edge)
    {
        if (_selected is null) return EdgeRole.Normal;
        if (ReferenceEquals(edge.From, _selected)) return EdgeRole.Outgoing;
        if (ReferenceEquals(edge.To, _selected)) return EdgeRole.Incoming;
        return EdgeRole.Faded;
    }

    private Color EdgeColor(GraphEdge edge, EdgeRole role)
    {
        double p = Math.Clamp(double.IsFinite(edge.Probability) ? edge.Probability : 0, 0, 1);
        return role switch
        {
            EdgeRole.Outgoing => _style.Accent,
            EdgeRole.Incoming => Color.FromArgb(210, _style.Incoming),
            EdgeRole.Faded => Color.FromArgb(40, _style.Edge),
            _ => Color.FromArgb((int)(110 + 145 * p), _style.Edge), // more probable = more opaque
        };
    }

    private void DrawEdge(Graphics g, GraphEdge edge, EdgeRole role, EdgeGeometry geometry)
    {
        float width = EdgeGeometry.StrokeWidth(edge.Probability);
        if (role == EdgeRole.Outgoing) width += 0.8f;
        var color = EdgeColor(edge, role);

        using (var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Flat })
            g.DrawBezier(pen, geometry.Start, geometry.Control1, geometry.Control2, geometry.End);

        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, geometry.ArrowHead(width));
    }

    /// <summary>
    /// Greedy label placement: each label takes the first candidate position along its edge that
    /// overlaps neither an already placed label nor a node. Highlighted edges choose first.
    /// Returns the labels in painting order (highlighted last, i.e. on top).
    /// </summary>
    private List<(GraphEdge Edge, EdgeRole Role, RectangleF Box, string Text)> PlaceLabels(
        Graphics g, IEnumerable<(GraphEdge Edge, EdgeRole Role, EdgeGeometry Geometry)> edges)
    {
        const float r = GraphNode.Radius;
        var nodeBoxes = _graph.Nodes.Select(n => new RectangleF(n.Position.X - r, n.Position.Y - r, 2 * r, 2 * r)).ToList();
        var placed = new List<(GraphEdge Edge, EdgeRole Role, RectangleF Box, string Text)>();

        // Faded labels are hidden to keep the focus on the selected state's transitions.
        foreach (var (edge, role, geometry) in edges.Where(x => x.Role != EdgeRole.Faded).OrderByDescending(x => x.Role))
        {
            string text = GraphStyle.FormatProbability(edge.Probability);
            var size = g.MeasureString(text, _style.LabelFont, PointF.Empty, StringFormat.GenericTypographic);
            RectangleF BoxAt(PointF p) => new(p.X - size.Width / 2 - 4, p.Y - size.Height / 2 - 2, size.Width + 8, size.Height + 4);

            var box = geometry.LabelCandidates()
                .Select(BoxAt)
                .Cast<RectangleF?>()
                .FirstOrDefault(b => !placed.Any(p => p.Box.IntersectsWith(b!.Value)) && !nodeBoxes.Any(n => n.IntersectsWith(b!.Value)))
                ?? BoxAt(geometry.LabelAnchor);

            placed.Add((edge, role, box, text));
        }

        placed.Reverse();
        return placed;
    }

    private void DrawEdgeLabel(Graphics g, GraphEdge edge, EdgeRole role, RectangleF box, string text)
    {
        var color = EdgeColor(edge, role);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var textColor = role == EdgeRole.Normal ? _style.NodeText : color;

        using (var path = RoundedRectangle(box, 5f))
        {
            using var fill = new SolidBrush(_style.LabelBackground);
            g.FillPath(fill, path);
            using var border = new Pen(Color.FromArgb(Math.Min(color.A, (byte)160), color), role == EdgeRole.Normal ? 0.8f : 1.4f);
            g.DrawPath(border, path);
        }

        using var textBrush = new SolidBrush(Color.FromArgb(255, textColor));
        g.DrawString(text, _style.LabelFont, textBrush, box.X + 4, box.Y + 2, StringFormat.GenericTypographic);
    }

    private void DrawNode(Graphics g, GraphNode node)
    {
        const float r = GraphNode.Radius;
        var circle = new RectangleF(node.Position.X - r, node.Position.Y - r, 2 * r, 2 * r);
        bool isSelected = ReferenceEquals(node, _selected);
        bool isHovered = ReferenceEquals(node, _hovered);
        bool isFaded = _selected is not null && !isSelected && !IsNeighbourOfSelection(node);

        // Soft drop shadow
        using (var shadow = new SolidBrush(_style.NodeShadow))
            g.FillEllipse(shadow, circle.X + 1.5f, circle.Y + 3f, circle.Width, circle.Height);

        // Vertical gradient fill
        using (var fill = new LinearGradientBrush(circle,
                   isSelected ? _style.SelectedFillTop : _style.NodeFillTop,
                   isSelected ? _style.SelectedFillBottom : _style.NodeFillBottom,
                   LinearGradientMode.Vertical))
            g.FillEllipse(fill, circle);

        // Border: accent when selected, lighter blue on hover, faded when unrelated to the selection
        Color borderColor = isSelected ? _style.Accent : isHovered ? _style.HoverBorder : _style.NodeBorder;
        if (isFaded) borderColor = Color.FromArgb(90, borderColor);
        float borderWidth = isSelected ? 3f : isHovered ? 2.4f : 1.8f;
        using (var border = new Pen(borderColor, borderWidth))
        {
            g.DrawEllipse(border, circle);
            if (node.IsAbsorbing)
            {
                var inner = RectangleF.Inflate(circle, -5f, -5f);
                using var innerPen = new Pen(borderColor, 1.3f);
                g.DrawEllipse(innerPen, inner);
            }
        }

        // Label (shrunk, then ellipsised, to fit inside the circle) and optional π₀ line
        var textColor = isFaded ? Color.FromArgb(110, _style.NodeText) : _style.NodeText;
        bool showInitial = node.InitialProbability != 0;
        float maxTextWidth = 2 * r - 8;
        var font = FitNodeFont(g, node.Label, maxTextWidth);
        float nameY = showInitial ? node.Position.Y - 8 : node.Position.Y;

        using (var format = new StringFormat
               {
                   Alignment = StringAlignment.Center,
                   LineAlignment = StringAlignment.Center,
                   Trimming = StringTrimming.EllipsisCharacter,
                   FormatFlags = StringFormatFlags.NoWrap,
               })
        using (var brush = new SolidBrush(textColor))
        {
            g.DrawString(node.Label, font, brush,
                new RectangleF(node.Position.X - maxTextWidth / 2, nameY - font.Height / 2f - 1, maxTextWidth, font.Height + 2), format);

            if (showInitial)
            {
                using var subBrush = new SolidBrush(isFaded ? Color.FromArgb(110, _style.NodeSubText) : _style.NodeSubText);
                g.DrawString($"π₀ {GraphStyle.FormatProbability(node.InitialProbability)}", _style.NodeSmallFont, subBrush,
                    new RectangleF(node.Position.X - maxTextWidth / 2, node.Position.Y + 3, maxTextWidth, 16), format);
            }
        }
    }

    /// <summary>Largest font (13 → 9 px) at which <paramref name="text"/> fits; longer names are ellipsised.</summary>
    private Font FitNodeFont(Graphics g, string text, float maxWidth)
    {
        for (float size = 13f; size >= 9f; size -= 1f)
        {
            var font = size == 13f ? _style.NodeFont : GetScaledNodeFont(size);
            // Same width as the rectangle the label is drawn into, so an accepted size never gets ellipsised.
            if (g.MeasureString(text, font).Width <= maxWidth) return font;
        }
        return GetScaledNodeFont(9f);
    }

    private Font GetScaledNodeFont(float size)
    {
        if (!_scaledNodeFonts.TryGetValue(size, out var font))
            _scaledNodeFonts[size] = font = new Font(_style.NodeFont.FontFamily, size, _style.NodeFont.Style, GraphicsUnit.Pixel);
        return font;
    }

    private bool IsNeighbourOfSelection(GraphNode node)
        => _selected is not null && _graph.Edges.Any(e =>
            (ReferenceEquals(e.From, _selected) && ReferenceEquals(e.To, node)) ||
            (ReferenceEquals(e.To, _selected) && ReferenceEquals(e.From, node)));

    /// <summary>Light dot grid in world space; it moves and scales with pan/zoom, which makes navigation feel physical.</summary>
    private void DrawBackgroundGrid(Graphics g)
    {
        float spacing = GridSpacing * _zoom;
        while (spacing < 14f) spacing *= 2; // avoid a dense carpet of dots when zoomed far out

        float startX = _pan.X % spacing, startY = _pan.Y % spacing;
        using var brush = new SolidBrush(_style.GridDot);
        for (float x = startX; x < ClientSize.Width; x += spacing)
            for (float y = startY; y < ClientSize.Height; y += spacing)
                g.FillRectangle(brush, x - 1, y - 1, 2, 2);
    }

    private void DrawHint(Graphics g)
    {
        const string hint = "Wheel: zoom · Drag node: move · Drag background: pan · Double-click: fit";
        var size = TextRenderer.MeasureText(hint, _style.HintFont);
        TextRenderer.DrawText(g, hint, _style.HintFont, new Point(10, ClientSize.Height - size.Height - 8), _style.HintText);
    }

    private static GraphicsPath RoundedRectangle(RectangleF rect, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // ================================================================== mouse & keyboard

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        _lastMouse = e.Location;

        if (e.Button == MouseButtons.Left)
        {
            var world = ScreenToWorld(e.Location);
            var node = _graph.HitTest(world);
            SelectState(node?.StateId);

            if (node is not null)
            {
                _draggedNode = node;
                _dragOffset = new PointF(node.Position.X - world.X, node.Position.Y - world.Y);
                Cursor = Cursors.SizeAll;
            }
            else
            {
                _isPanning = true;
            }
        }
        else if (e.Button == MouseButtons.Middle)
        {
            _isPanning = true;
        }

        if (_isPanning) Cursor = Cursors.Hand;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_draggedNode is not null)
        {
            _fitOnResize = false;
            var world = ScreenToWorld(e.Location);
            _draggedNode.Position = new PointF(world.X + _dragOffset.X, world.Y + _dragOffset.Y);
            Invalidate();
        }
        else if (_isPanning)
        {
            _fitOnResize = false;
            _pan = new PointF(_pan.X + e.X - _lastMouse.X, _pan.Y + e.Y - _lastMouse.Y);
            Invalidate();
        }
        else
        {
            UpdateHover(_graph.HitTest(ScreenToWorld(e.Location)));
        }
        _lastMouse = e.Location;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _draggedNode = null;
        _isPanning = false;
        Cursor = _hovered is null ? Cursors.Default : Cursors.Hand;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        UpdateHover(null);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && _graph.HitTest(ScreenToWorld(e.Location)) is null)
            ZoomToFit();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomAt(e.Location, e.Delta > 0 ? WheelZoomFactor : 1f / WheelZoomFactor);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Add or Keys.Oemplus: ZoomIn(); break;
            case Keys.Subtract or Keys.OemMinus: ZoomOut(); break;
            case Keys.D0 or Keys.NumPad0: ZoomToFit(); break;
            case Keys.Escape: SelectState(null); break;
            default: return;
        }
        e.Handled = true;
    }

    private void UpdateHover(GraphNode? node)
    {
        if (ReferenceEquals(node, _hovered)) return;
        _hovered = node;
        Cursor = node is null ? Cursors.Default : Cursors.Hand;

        string tip = node is null ? string.Empty : BuildTooltip(node);
        _toolTip.SetToolTip(this, tip);
        Invalidate();
    }

    private string BuildTooltip(GraphNode node)
    {
        var lines = new List<string> { node.Label };
        if (!string.IsNullOrWhiteSpace(node.Description)) lines.Add(node.Description);
        var outgoing = _graph.OutgoingEdges(node).OrderByDescending(e => e.Probability)
            .Select(e => $"→ {e.To.Label}: {GraphStyle.FormatProbability(e.Probability)}");
        lines.AddRange(outgoing);
        if (node.IsAbsorbing) lines.Add("Absorbing state");
        return string.Join(Environment.NewLine, lines);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _style.Dispose();
            _toolTip.Dispose();
            foreach (var font in _scaledNodeFonts.Values) font.Dispose();
        }
        base.Dispose(disposing);
    }
}
