using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AniGames.App.Services;

public enum FocusDirection { Left, Right, Up, Down }

/// <summary>
/// Moteur de navigation manette : un calque de nœuds + navigation spatiale
/// (plus proche voisin dans la direction demandée).
/// </summary>
public sealed class FocusLayer
{
    private readonly List<FocusNode> _nodes = new();
    private int _currentIndex = -1;

    public IReadOnlyList<FocusNode> Nodes => _nodes;
    public FocusNode? Current => _currentIndex >= 0 && _currentIndex < _nodes.Count ? _nodes[_currentIndex] : null;
    public FrameworkElement Root { get; }
    public bool IsDefaultLayer { get; set; }

    public FocusLayer(FrameworkElement root) => Root = root;

    public void Clear() => _nodes.Clear();

    public void AddNode(FocusNode node) => _nodes.Add(node);

    /// <summary>Marque la navigation du sous-arbre : collecte les éléments focusables.</summary>
    public void ScanHierarchy(Visual parent)
    {
        foreach (var n in CollectFrom(parent))
            _nodes.Add(n);
    }

    private static IEnumerable<FocusNode> CollectFrom(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            // Si la branche est masquée ou déclarée non interactive (overlay ouvert),
            // on ne collecte pas ses éléments : pas de fuite de focus.
            if (child is FrameworkElement fe && (!fe.IsHitTestVisible || fe.Visibility != Visibility.Visible))
                continue;

            if (child is FrameworkElement target && FocusService.GetIsFocusable(target))
            {
                var node = new FocusNode
                {
                    Target = target,
                    IsAdjustable = FocusService.GetAdjustable(target),
                    AdjustAction = FocusService.CreateAdjust(target),
                    ActivateAction = null
                };
                yield return node;
            }

            foreach (var nested in CollectFrom(child))
                yield return nested;
        }
    }

    public void FocusDefault(Visual root)
    {
        var defaults = _nodes.Where(n => n.IsEnabled && n.Target is FrameworkElement fe && FocusService.GetIsDefault(fe))
            .OrderBy(n => YOf(n, root)).ThenBy(n => XOf(n, root)).ToList();
        var first = defaults.Count > 0 ? defaults[0] : null;
        if (first != null)
            SetCurrent(first);
        else
            FocusFirst(root);
    }

    public void FocusFirst(Visual root)
    {
        var enabled = _nodes.Where(n => n.IsEnabled)
            .OrderByDescending(n => n.Target is FrameworkElement fe && FocusService.GetIsDefault(fe))
            .ThenBy(n => YOf(n, root)).ThenBy(n => XOf(n, root)).ToList();
        if (enabled.Count == 0) return;
        SetCurrent(enabled[0]);
    }

    private FocusNode? FindNeighbor(FocusDirection dir, Visual root)
    {
        var current = Current;
        if (current == null) return null;
        var curBounds = current.GetBounds(root);
        if (curBounds.IsEmpty) return null;

        var cx = (curBounds.Left + curBounds.Right) / 2;
        var cy = (curBounds.Top + curBounds.Bottom) / 2;

        FocusNode? best = null;
        double bestScore = double.MaxValue;

        foreach (var n in _nodes)
        {
            if (!n.IsEnabled || ReferenceEquals(n, current)) continue;
            var b = n.GetBounds(root);
            if (b.IsEmpty) continue;
            double nx = (b.Left + b.Right) / 2;
            double ny = (b.Top + b.Bottom) / 2;

            double dx = nx - cx;
            double dy = ny - cy;
            bool ok;
            switch (dir)
            {
                case FocusDirection.Right: ok = dx > 0; break;
                case FocusDirection.Left: ok = dx < 0; break;
                case FocusDirection.Up: ok = dy < 0; break;
                default: ok = dy > 0; break;
            }
            if (!ok) continue;

            // Pénalise le déplacement diagonal : le voisin aligné verticalement est favorisé.
            double verticalOverlap = Math.Min(curBounds.Bottom, b.Bottom) - Math.Max(curBounds.Top, b.Top);
            double horizontalOverlap = Math.Min(curBounds.Right, b.Right) - Math.Max(curBounds.Left, b.Left);

            double score;
            if (dir is FocusDirection.Left or FocusDirection.Right)
            {
                // Empêche strictement de sauter sur une autre ligne (ex: vers le dock) en naviguant à gauche/droite
                if (verticalOverlap <= 0) continue;
                score = Math.Abs(dx);
            }
            else
            {
                // Permet de sauter à une colonne non alignée (avec pénalité) pour Up/Down
                double penalty = horizontalOverlap <= 0 ? Math.Abs(dx) * 30.0 : 0;
                score = Math.Abs(dy) + penalty;
            }

            if (score < bestScore)
            {
                bestScore = score;
                best = n;
            }
        }
        return best;
    }

    public bool Move(FocusDirection dir, Visual root)
    {
        var cur = Current;
        if (cur == null) return false;

        if (dir is FocusDirection.Left or FocusDirection.Right && cur.IsAdjustable)
        {
            int delta = dir == FocusDirection.Right ? 1 : -1;
            cur.AdjustAction?.Invoke(delta);
            return false;
        }

        var next = FindNeighbor(dir, root);
        if (next == null) return false;
        SetCurrent(next);
        return true;
    }

    public void SetCurrent(FocusNode node)
    {
        foreach (var n in _nodes)
            n.IsActive = false;

        node.IsActive = true;
        _currentIndex = _nodes.IndexOf(node);

        if (node.Target is Button b) b.Focus();
        else node.Target.Focus();

        try { node.Target.BringIntoView(); } catch { }
    }

    private static double XOf(FocusNode n, Visual root)
    {
        var r = n.GetBounds(root);
        return r.IsEmpty ? 0 : r.Left;
    }

    private static double YOf(FocusNode n, Visual root)
    {
        var r = n.GetBounds(root);
        return r.IsEmpty ? 0 : r.Top;
    }
}

/// <summary>
/// Service singleton piloté par les pages. Gère une pile de calques de focus
/// (page principale / centre rapide / modales).
/// </summary>
public sealed class FocusService
{
    public static FocusService Instance { get; } = new();

    private readonly Stack<FocusLayer> _layers = new();
    private Visual? _root;

    public event EventHandler? FocusChanged;
    public event EventHandler? RebuildRequested;

    private FocusService() { }

    public Visual? Root => _root;

    public void SetRoot(Visual root) => _root = root;

    public FocusLayer? CurrentLayer => _layers.Count > 0 ? _layers.Peek() : null;

    public void PushLayer(FocusLayer layer)
    {
        _layers.Push(layer);
        layer.FocusFirst(_root!);
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }

    public void PopLayer()
    {
        if (_layers.Count == 0) return;
        _layers.Pop();
        CurrentLayer?.FocusFirst(_root!);
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Les pages l'appellent après modification de leur contenu (filtres, etc.).</summary>
    public void RequestRebuild()
    {
        RebuildRequested?.Invoke(this, EventArgs.Empty);
        var layer = CurrentLayer;
        if (layer != null && _root != null)
            Rebuild(layer);
    }

    public void Rebuild(FocusLayer layer)
    {
        layer.Clear();
        if (layer.Root is Visual v) layer.ScanHierarchy(v);
        layer.FocusFirst(_root!);
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ClearFocusOfCurrent()
    {
        var l = CurrentLayer;
        if (l?.Current != null)
        {
            try { l.Current.Target.Focus(); } catch { }
        }
    }

    public bool Move(FocusDirection dir)
    {
        var layer = CurrentLayer;
        if (layer == null || _root == null) return false;
        var moved = layer.Move(dir, _root);
        if (moved) FocusChanged?.Invoke(this, EventArgs.Empty);
        AutoOpenKeyboard(layer);
        return moved;
    }

    public void Activate()
    {
        var node = CurrentLayer?.Current;
        if (node == null) return;

        // Champ de saisie : ouvre le clavier virtuel (expérience console).
        if (node.Target is TextBox or PasswordBox)
        {
            if (node.Target is TextBox tb) VirtualKeyboardService.Instance.Open(tb);
            else if (node.Target is PasswordBox pb) VirtualKeyboardService.Instance.Open(pb);
            return;
        }

        if (node.Target is Button b)
        {
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return;
        }
        // RadioButton / ToggleButton / CheckBox : un clic déclenche la bascule.
        if (node.Target is System.Windows.Controls.Primitives.ToggleButton toggle)
        {
            toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            return;
        }
        node.ActivateAction?.Invoke();
    }

    /// <summary>Ouvre le clavier virtuel si le focus courant est un champ de saisie.</summary>
    private void AutoOpenKeyboard(FocusLayer layer)
    {
        var node = layer.Current;
        if (node == null) return;
        if (node.Target is TextBox tb)
        {
            if (!VirtualKeyboardService.Instance.IsOpen || !ReferenceEquals(VirtualKeyboardService.Instance.Target, tb))
                VirtualKeyboardService.Instance.Open(tb);
        }
        else if (node.Target is PasswordBox pb)
        {
            if (!VirtualKeyboardService.Instance.IsOpen || !ReferenceEquals(VirtualKeyboardService.Instance.Target, pb))
                VirtualKeyboardService.Instance.Open(pb);
        }
    }

    // ---- Propriétés attachées ----
    public static readonly DependencyProperty IsFocusableProperty =
        DependencyProperty.RegisterAttached("IsFocusable", typeof(bool), typeof(FocusService),
            new PropertyMetadata(false));

    /// <summary>Élément préféré en focus initial (tri Y puis X parmi les marqués).</summary>
    public static readonly DependencyProperty IsDefaultProperty =
        DependencyProperty.RegisterAttached("IsDefault", typeof(bool), typeof(FocusService),
            new PropertyMetadata(false));

    public static bool GetIsDefault(DependencyObject obj) => (bool)obj.GetValue(IsDefaultProperty);
    public static void SetIsDefault(DependencyObject obj, bool value) => obj.SetValue(IsDefaultProperty, value);

    public static readonly DependencyProperty AdjustableProperty =
        DependencyProperty.RegisterAttached("Adjustable", typeof(bool), typeof(FocusService),
            new PropertyMetadata(false, OnAdjustableChanged));

    public static readonly DependencyProperty MinValueProperty =
        DependencyProperty.RegisterAttached("MinValue", typeof(double), typeof(FocusService), new PropertyMetadata(0.0));

    public static readonly DependencyProperty MaxValueProperty =
        DependencyProperty.RegisterAttached("MaxValue", typeof(double), typeof(FocusService), new PropertyMetadata(100.0));

    public static bool GetIsFocusable(DependencyObject obj) => (bool)obj.GetValue(IsFocusableProperty);
    public static void SetIsFocusable(DependencyObject obj, bool value) => obj.SetValue(IsFocusableProperty, value);

    public static bool GetAdjustable(DependencyObject obj) => (bool)obj.GetValue(AdjustableProperty);
    public static void SetAdjustable(DependencyObject obj, bool value) => obj.SetValue(AdjustableProperty, value);

    public static double GetMinValue(DependencyObject obj) => (double)obj.GetValue(MinValueProperty);
    public static void SetMinValue(DependencyObject obj, double value) => obj.SetValue(MinValueProperty, value);

    public static double GetMaxValue(DependencyObject obj) => (double)obj.GetValue(MaxValueProperty);
    public static void SetMaxValue(DependencyObject obj, double value) => obj.SetValue(MaxValueProperty, value);

    private static void OnAdjustableChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) { }

    public static Action<int>? CreateAdjust(FrameworkElement fe)
    {
        if (fe is Slider slider)
            return delta =>
            {
                slider.Value = Math.Clamp(slider.Value + delta * slider.TickFrequency, GetMinValue(slider), GetMaxValue(slider));
            };

        // Remonte l'arbre visuel : le nœud focusé peut être un bouton interne
        // à un contrôle ajustable (ex: AniSettingRow).
        for (var current = fe as DependencyObject; current != null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is IAdjustableFocus adjustable)
                return adjustable.Adjust;

            if (current is FrameworkElement fw && fw.DataContext is IAdjustableFocus viaContext)
                return viaContext.Adjust;
        }

        // Boutons avec commandes "plus"/"moins"
        return null;
    }
}

/// <summary>Permet à un contrôle d'être ajusté avec la croix directionnelle.</summary>
public interface IAdjustableFocus
{
    void Adjust(int delta);
}

/// <summary>Attaches de navigation pour déclarer des tiles cliquables non-bouton.</summary>
public static class FocusHelpers
{
    public static void MakeFocusable(FrameworkElement element, Action? activate = null)
    {
        FocusService.SetIsFocusable(element, true);
    }
}