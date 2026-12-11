using System.Collections.ObjectModel;
using System.Windows.Controls;

namespace HarborShell;

public sealed class SessionGroup
{
    public string Name { get; }
    public ObservableCollection<SessionNode> Sessions { get; } = [];
    public SessionGroup(string name) => Name = name;
}
public sealed class SessionNode
{
    public SessionProfile Profile { get; }
    public string Name => Profile.Name;
    public string Detail => Profile.Detail;
    public SessionNode(SessionProfile profile) => Profile = profile;
}
public sealed class TerminalTab
{
    public SessionProfile Profile { get; set; }
    public bool Connecting { get; set; }
    public List<string> History { get; } = [];
    public int HistoryIndex { get; set; }
    public SshSession? Session { get; set; }
    public TerminalView View { get; }
    public TerminalScreen Screen => View.Screen;
    public TabItem Tab { get; }
    public TerminalTab(SessionProfile profile)
    {
        Profile = profile;
        View = new TerminalView();
        Tab = new TabItem { Header = profile.Name, Content = View, ToolTip = profile.Detail };
    }
}
