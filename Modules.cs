using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;

internal enum FeatureState { Unknown, Threatened, Removed }

internal interface IFeatureModule
{
    string Name { get; }
    string Description { get; }
    string ActionLabel { get; }
    FeatureState Detect(int windows11Build);
    string DescribeState(FeatureState state);
    void Open(Window owner);
}

internal sealed class WordPadModule : IFeatureModule
{
    public string Name { get { return "WordPad"; } }
    public string Description { get { return Strings.Get("Editor de documentos RTF"); } }
    public string ActionLabel { get { return Strings.Get("Ver opciones"); } }

    public FeatureState Detect(int windows11Build)
    {
        if (windows11Build >= 26100)
            return FeatureState.Removed;
        return windows11Build >= 22000 && Scan.HasWordPad() ? FeatureState.Threatened : FeatureState.Unknown;
    }

    public void Open(Window owner)
    {
        new WordPadOptions { Owner = owner }.ShowDialog();
    }

    public string DescribeState(FeatureState state)
    {
        switch (state)
        {
            case FeatureState.Removed: return Strings.Get("Eliminado en Windows 11 24H2");
            case FeatureState.Threatened: return Strings.Get("Detectado · retirado a partir de Windows 11 24H2");
            default: return Strings.Get("WordPad no detectado");
        }
    }
}

internal sealed class WordPadOptions : Window
{
    private sealed class Alternative
    {
        public readonly string Name, Description, PackageId, Website;

        public Alternative(string name, string description, string packageId = null, string website = null)
        {
            Name = name;
            Description = description;
            PackageId = packageId;
            Website = website;
        }

        public override string ToString() { return Strings.Get(Name); }
    }

    private static readonly Alternative[] Alternatives =
    {
        new Alternative("LibreOffice Writer · recomendado", "Editor completo con lectura y guardado de RTF.",
            "TheDocumentFoundation.LibreOffice", "https://www.libreoffice.org/download/"),
        new Alternative("Apache OpenOffice Writer", "Suite ofimática con edición de RTF.",
            "Apache.OpenOffice", "https://www.openoffice.org/download/"),
        new Alternative("Editor RTF de WinPreserve", "Edición básica y guardado de copias sin instalar nada.")
    };

    private readonly ComboBox choices = new ComboBox { ItemsSource = Alternatives, Margin = new Thickness(0, 5, 0, 8) };
    private readonly TextBlock description = new TextBlock { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap };
    private readonly Button primary = new Button { Padding = new Thickness(10, 5, 10, 5) };
    private readonly Button website = new Button { Content = Strings.Get("Descarga oficial"), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 5, 10, 5) };

    public WordPadOptions()
    {
        Title = Strings.Get("Opciones para WordPad");
        Width = 500;
        MinWidth = 370;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        FontSize = 14;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            Text = Strings.Get("Reinstalación de WordPad"),
            FontWeight = FontWeights.SemiBold
        });
        panel.Children.Add(new TextBlock
        {
            Text = Strings.Get("Microsoft no ofrece una reinstalación oficial de WordPad en Windows 11 24H2 y versiones posteriores."),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 14)
        });
        panel.Children.Add(new Label { Content = Strings.Get("Alternativas de código abierto"), Target = choices, Padding = new Thickness(0) });
        panel.Children.Add(choices);
        panel.Children.Add(description);
        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 8) };
        actions.Children.Add(primary);
        actions.Children.Add(website);
        panel.Children.Add(actions);
        panel.Children.Add(status);
        Content = panel;

        choices.SelectionChanged += delegate { UpdateChoice(); };
        primary.Click += async delegate { await ActivateChoice(); };
        website.Click += delegate { OpenWebsite(((Alternative)choices.SelectedItem).Website); };
        choices.SelectedIndex = 0;
    }

    private void UpdateChoice()
    {
        var choice = (Alternative)choices.SelectedItem;
        description.Text = Strings.Get(choice.Description);
        primary.Content = choice.PackageId == null ? Strings.Get("Abrir editor RTF") : Strings.Get("Instalar con WinGet");
        website.Visibility = choice.Website == null ? Visibility.Collapsed : Visibility.Visible;
        status.Text = "";
    }

    private async Task ActivateChoice()
    {
        var choice = (Alternative)choices.SelectedItem;
        if (choice.PackageId == null)
        {
            var editor = new RtfEditor { Owner = Owner };
            Close();
            editor.Show();
            return;
        }

        if (MessageBox.Show(this, string.Format(Strings.Get("WinGet descargará y ejecutará el instalador de {0}. Windows puede pedirte permisos."), choice.PackageId), Title, MessageBoxButton.OKCancel,
            MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            return;

        choices.IsEnabled = primary.IsEnabled = website.IsEnabled = false;
        status.Text = Strings.Get("Instalación en curso…");
        try
        {
            var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Microsoft\WindowsApps\winget.exe");
            int exitCode;
            using (var process = Process.Start(new ProcessStartInfo(alias,
                "install --id " + choice.PackageId + " --exact --source winget --interactive")
            {
                UseShellExecute = false
            }))
            {
                exitCode = await Task.Run(delegate { process.WaitForExit(); return process.ExitCode; });
            }
            status.Text = exitCode == 0 ? Strings.Get("Instalación completada.") :
                Strings.Get("WinGet no completó la instalación. Puedes usar la descarga oficial.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            status.Text = Strings.Get("WinGet no está disponible. Puedes usar la descarga oficial.");
        }
        finally
        {
            choices.IsEnabled = primary.IsEnabled = website.IsEnabled = true;
        }
    }

    private void OpenWebsite(string url)
    {
        try
        {
            using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            status.Text = Strings.Get("No se pudo abrir el navegador.");
        }
    }
}

internal sealed class RtfEditor : Window
{
    private readonly RichTextBox editor = new RichTextBox
    {
        Margin = new Thickness(16),
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private string sourcePath;
    private bool dirty;

    public RtfEditor()
    {
        Title = Strings.Get("Editor RTF · WinPreserve");
        Width = 690;
        Height = 520;
        MinWidth = 360;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new DockPanel();
        var header = new StackPanel { Margin = new Thickness(16, 12, 16, 0) };
        var tools = new WrapPanel();
        AddButton(tools, Strings.Get("Abrir RTF"), OpenFile);
        AddButton(tools, Strings.Get("Guardar copia"), SaveCopy);
        AddButton(tools, Strings.Get("Negrita"), delegate { Format(EditingCommands.ToggleBold); });
        AddButton(tools, Strings.Get("Cursiva"), delegate { Format(EditingCommands.ToggleItalic); });
        header.Children.Add(tools);
        header.Children.Add(new TextBlock
        {
            Text = Strings.Get("Editor básico. Algunos formatos avanzados pueden cambiar al guardar."),
            TextWrapping = TextWrapping.Wrap
        });
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);
        layout.Children.Add(editor);
        Content = layout;
        editor.TextChanged += delegate { dirty = true; };
        Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args)
        {
            args.Cancel = !CanDiscard();
        };
    }

    private void OpenFile()
    {
        var dialog = new OpenFileDialog { Filter = Strings.Get("Documentos RTF (*.rtf)|*.rtf") };
        if (dialog.ShowDialog(this) != true || !CanDiscard())
            return;

        var document = new FlowDocument();
        try
        {
            using (var input = File.OpenRead(dialog.FileName))
                new TextRange(document.ContentStart, document.ContentEnd).Load(input, DataFormats.Rtf);
            editor.Document = document;
            sourcePath = dialog.FileName;
            dirty = false;
        }
        catch (IOException)
        {
            MessageBox.Show(this, Strings.Get("No se pudo leer el documento."), Title);
        }
        catch (ArgumentException)
        {
            MessageBox.Show(this, Strings.Get("El archivo no contiene un documento RTF válido."), Title);
        }
        catch (UnauthorizedAccessException)
        {
            MessageBox.Show(this, Strings.Get("No tienes permiso para abrir el documento."), Title);
        }
    }

    private void SaveCopy()
    {
        var dialog = new SaveFileDialog
        {
            Filter = Strings.Get("Documentos RTF (*.rtf)|*.rtf"),
            DefaultExt = ".rtf",
            FileName = sourcePath == null ? Strings.Get("Documento.rtf") : Path.GetFileNameWithoutExtension(sourcePath) + Strings.Get(" - copia.rtf")
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            using (var data = new MemoryStream())
            {
                new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Save(data, DataFormats.Rtf);
                using (var output = new FileStream(dialog.FileName, FileMode.CreateNew))
                {
                    data.Position = 0;
                    data.CopyTo(output);
                }
            }
            dirty = false;
        }
        catch (IOException)
        {
            MessageBox.Show(this, Strings.Get("No se pudo guardar la copia. Elige un nombre nuevo y una carpeta accesible."), Title);
        }
        catch (UnauthorizedAccessException)
        {
            MessageBox.Show(this, Strings.Get("No tienes permiso para guardar en esa carpeta."), Title);
        }
    }

    private bool CanDiscard()
    {
        return !dirty || MessageBox.Show(this, Strings.Get("¿Descartar los cambios sin guardar?"), Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private void Format(System.Windows.Input.RoutedUICommand command)
    {
        editor.Focus();
        command.Execute(null, editor);
    }

    private static void AddButton(Panel panel, string label, Action action)
    {
        var button = new Button { Content = label, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 8) };
        button.Click += delegate { action(); };
        panel.Children.Add(button);
    }
}
