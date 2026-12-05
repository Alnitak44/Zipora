using System.Windows;
using Wpf.Ui.Controls;
using Zipora.Services;

namespace Zipora.Dialogs;

public partial class PasswordManagerDialog : FluentWindow
{
    private sealed record PasswordEntry(string Value, int Number)
    {
    }

    public PasswordManagerDialog()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (!PortableVaultDialog.EnsureUnlocked(this)) { Close(); return; }
            ImportLocalButton.Visibility = LockVaultButton.Visibility = AppStorage.IsPortable ? Visibility.Visible : Visibility.Collapsed;
            RefreshList();
        };
        Backdrop.ApplyFromSetting(this);
    }

    private void RefreshList()
    {
        var passwords = PasswordStore.Load();
        // 一次性整体赋值，避免逐条 Items.Add 触发 N 次集合变更通知与容器生成
        // （逐条添加在长列表上会反复让 ScrollViewer 重新测量）。
        var entries = new List<PasswordEntry>(passwords.Count);
        for (var i = 0; i < passwords.Count; i++) entries.Add(new PasswordEntry(passwords[i], i + 1));
        PasswordList.ItemsSource = entries;
        CountText.Text = $"已保存 {passwords.Count} / {PasswordStore.MaxPasswords} 个密码。" +
            (AppStorage.IsPortable ? "主密码加密，随 U 盘携带。" : "密码使用当前 Windows 用户的加密保护。");
        if (AppStorage.IsPortable && PasswordStore.PortableVault.RecoveredBackup)
            StatusText.Text = "主文件无法读取，已打开上次备份；最近一次修改可能未包含在备份中。";
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        if (PasswordStore.TryAdd(NewPasswordBox.Text, out var message))
        {
            NewPasswordBox.Text = "";
            RefreshList();
        }
        StatusText.Text = message;
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (PasswordList.SelectedItem is not PasswordEntry entry)
        {
            StatusText.Text = "请选择要删除的密码。";
            return;
        }
        try { PasswordStore.Remove(entry.Value); }
        catch (Exception ex) { StatusText.Text = "未删除：" + ex.Message; return; }
        RefreshList();
        StatusText.Text = "已删除。";
    }

    private void LockVault_Click(object sender, RoutedEventArgs e) { PasswordStore.Lock(); Close(); }
    private void ImportLocal_Click(object sender, RoutedEventArgs e)
    {
        if (!NoticeDialog.Confirm("导入本机密码",
            "将此 Windows 用户在普通版保存的密码复制到便携密码库？原密码库不会被修改。",
            NoticeKind.Info, "导入", "取消", owner: this)) return;
        try { int count = PasswordStore.ImportFromCurrentWindowsUser(); RefreshList(); StatusText.Text = $"已导入 {count} 个密码。"; }
        catch (Exception ex) { StatusText.Text = "未导入：" + ex.Message; }
    }
}
