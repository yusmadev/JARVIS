namespace Jarvis.Ui;

/// <summary>Prénom et classe : ce que Jarvis utilise pour s'adresser à l'élève.</summary>
internal sealed class IdentitySection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.NameField.Text = context.Config.StudentName;
        page.ClassField.Text = context.Config.ClassName;
        page.NameField.LostFocus += (_, _) => Save();
        page.ClassField.LostFocus += (_, _) => Save();
    }

    private void Save()
    {
        context.Config.StudentName = page.NameField.Text.Trim();
        context.Config.ClassName = page.ClassField.Text.Trim();
        context.Config.Save();
    }
}
