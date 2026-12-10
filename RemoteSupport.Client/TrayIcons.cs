namespace RemoteSupport.Client;

/// <summary>
/// В проде это два .ico-файла, встроенных как ресурсы (серый — ожидание,
/// зелёный с точкой — активная сессия). Здесь — программная генерация,
/// чтобы проект собирался без внешних бинарных ассетов.
/// </summary>
internal static class TrayIcons
{
    public static Icon Idle { get; } = Generate(Color.Gray);
    public static Icon ActiveSession { get; } = Generate(Color.LimeGreen);

    private static Icon Generate(Color color)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, 2, 2, 28, 28);
            using var pen = new Pen(Color.Black, 1.5f);
            g.DrawEllipse(pen, 2, 2, 28, 28);
        }
        nint hIcon = bmp.GetHicon();
        using var temp = Icon.FromHandle(hIcon);
        return (Icon)temp.Clone(); // клонируем, т.к. исходный handle будет освобождён
    }
}
