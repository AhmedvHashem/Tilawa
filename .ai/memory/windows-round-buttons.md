# Round icon buttons on Windows

On Windows every icon button in the title bar and in a pane's header is round: 32 across with a radius of 16, transparent until hovered or pressed, in a cell 36 wide. The user asked for this on 2026-12-27 as part of the Windows design system, so a new icon button there takes the same shape.

- **The app's own buttons** (reader, queue, the reader's text button) set the size and radius themselves. See [QueueToggle.xaml](../../Tilawa/windowsApp/Features/Player/QueueToggle.xaml).
- **WinUI's menu and Back buttons** come square from the `TitleBar` control. [MainWindow.xaml.cs](../../Tilawa/windowsApp/Shell/MainWindow.xaml.cs) resizes `PART_PaneToggleButton` and `PART_BackButton` once the title bar has loaded.
