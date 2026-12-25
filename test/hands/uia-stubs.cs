// Shapes only. Lets a machine without Windows type-check hands/uia.cs. Nothing here runs.
// Written from the public System.Windows.Automation reference, so it can be wrong where that was misread:
// the real check is the compile in Windows PowerShell 5.1, which test/hands-host.test.js does on Windows.
#pragma warning disable 67, 169, 649
namespace System.Windows
{
    public struct Point { public Point(double x, double y) { X = x; Y = y; } public double X, Y; }
    public struct Rect { public double X, Y, Width, Height; public bool IsEmpty { get { return false; } } }
}
namespace System.Windows.Automation
{
    using System.Collections;
    public class AutomationIdentifier { public string ProgrammaticName { get { return ""; } } }
    public class AutomationProperty : AutomationIdentifier { }
    public class AutomationPattern : AutomationIdentifier { }
    public class ControlType : AutomationIdentifier { }
    public abstract class Condition { }
    public class AndCondition : Condition { public AndCondition(params Condition[] c) { } }
    public class NotCondition : Condition { public NotCondition(Condition c) { } }
    public class PropertyCondition : Condition { public PropertyCondition(AutomationProperty p, object v) { } }
    [Flags] public enum TreeScope { Element = 1, Children = 2, Descendants = 4, Parent = 8, Ancestors = 16, Subtree = 7 }
    public enum AutomationElementMode { None, Full }
    public enum ToggleState { Off, On, Indeterminate }
    public enum ExpandCollapseState { Collapsed, Expanded, PartiallyExpanded, LeafNode }
    public enum ScrollAmount { LargeDecrement, SmallDecrement, NoAmount, LargeIncrement, SmallIncrement }
    public class ElementNotAvailableException : SystemException { }
    public class ElementNotEnabledException : InvalidOperationException { }
    public sealed class CacheRequest
    {
        public AutomationElementMode AutomationElementMode { get; set; }
        public TreeScope TreeScope { get; set; }
        public Condition TreeFilter { get; set; }
        public void Add(AutomationProperty p) { }
        public void Add(AutomationPattern p) { }
    }
    public class AutomationElementCollection : ICollection
    {
        public int Count { get { return 0; } }
        public bool IsSynchronized { get { return false; } }
        public object SyncRoot { get { return this; } }
        public void CopyTo(Array a, int i) { }
        public IEnumerator GetEnumerator() { yield break; }
    }
    public sealed class AutomationElement
    {
        public static readonly AutomationProperty NameProperty, ControlTypeProperty, RuntimeIdProperty, AutomationIdProperty, IsEnabledProperty,
            IsOffscreenProperty, IsPasswordProperty, HasKeyboardFocusProperty, IsTextPatternAvailableProperty;
        public struct AutomationElementInformation
        {
            public string Name { get { return ""; } }
            public int NativeWindowHandle { get { return 0; } }
            public bool IsPassword { get { return false; } }
            public Rect BoundingRectangle { get { return new Rect(); } }
        }
        public AutomationElementInformation Current { get { return new AutomationElementInformation(); } }
        public AutomationElementCollection CachedChildren { get { return null; } }
        public static AutomationElement FocusedElement { get { return null; } }
        public static AutomationElement FromHandle(IntPtr h) { return null; }
        public static AutomationElement FromPoint(Point p) { return null; }
        public AutomationElement GetUpdatedCache(CacheRequest r) { return null; }
        public object GetCachedPropertyValue(AutomationProperty p, bool ignoreDefault) { return null; }
        public bool TryGetCurrentPattern(AutomationPattern p, out object o) { o = null; return false; }
        public bool TryGetClickablePoint(out Point p) { p = new Point(); return false; }
        public void SetFocus() { }
    }
    public static class Automation
    {
        public static readonly Condition ControlViewCondition;
        public static bool Compare(AutomationElement a, AutomationElement b) { return false; }
    }
    public sealed class TreeWalker
    {
        public static readonly TreeWalker ControlViewWalker;
        public AutomationElement GetParent(AutomationElement e) { return null; }
    }
    public class BasePattern { }
    public class InvokePattern : BasePattern { public static readonly AutomationPattern Pattern; public void Invoke() { } }
    public class ScrollItemPattern : BasePattern { public static readonly AutomationPattern Pattern; public void ScrollIntoView() { } }
    public class TogglePattern : BasePattern
    {
        public static readonly AutomationPattern Pattern; public static readonly AutomationProperty ToggleStateProperty;
        public struct Info { public ToggleState ToggleState { get { return 0; } } }
        public Info Current { get { return new Info(); } }
        public void Toggle() { }
    }
    public class ValuePattern : BasePattern
    {
        public static readonly AutomationPattern Pattern; public static readonly AutomationProperty ValueProperty, IsReadOnlyProperty;
        public struct Info { public bool IsReadOnly { get { return false; } } }
        public Info Current { get { return new Info(); } }
        public void SetValue(string v) { }
    }
    public class SelectionItemPattern : BasePattern
    {
        public static readonly AutomationPattern Pattern; public static readonly AutomationProperty IsSelectedProperty;
        public void Select() { }
    }
    public class ExpandCollapsePattern : BasePattern
    {
        public static readonly AutomationPattern Pattern; public static readonly AutomationProperty ExpandCollapseStateProperty;
        public void Expand() { } public void Collapse() { }
    }
    public class ScrollPattern : BasePattern
    {
        public static readonly AutomationPattern Pattern; public static readonly AutomationProperty VerticalScrollPercentProperty;
        public struct Info { public bool VerticallyScrollable { get { return false; } } }
        public Info Current { get { return new Info(); } }
        public void ScrollVertical(ScrollAmount a) { }
    }
    public class TextPattern : BasePattern
    {
        public static readonly AutomationPattern Pattern;
        public Text.TextPatternRange DocumentRange { get { return null; } }
    }
}
namespace System.Windows.Automation.Text
{
    public enum TextPatternRangeEndpoint { Start, End }
    public class TextPatternRange
    {
        public string GetText(int max) { return ""; }
        public void Select() { }
        public TextPatternRange Clone() { return this; }
        public void MoveEndpointByRange(TextPatternRangeEndpoint e, TextPatternRange r, TextPatternRangeEndpoint t) { }
    }
}
