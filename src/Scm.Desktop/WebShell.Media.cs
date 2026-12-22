using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using Scm.Core;

namespace Scm.Desktop;
public sealed partial class WebShell
{
    string? FileDialog(string filter, bool multi = false)
    {
        var dlg = new OpenFileDialog
        {
            Filter = filter,
            Multiselect = multi
        };
        return dlg.ShowDialog(this) == true ? dlg.FileName : null;
    }

    string? SaveDialog(string filter, string name)
    {
        var dlg = new SaveFileDialog
        {
            Filter = filter,
            FileName = name
        };
        return dlg.ShowDialog(this) == true ? dlg.FileName : null;
    }

    object? ChoosePath(string kind, bool absolute)
    {
        if (kind == "folder" || kind == "root" || kind == "folders")
        {
            var dlg = new OpenFolderDialog
            {
                Title = "Choose folder",
                Multiselect = kind == "folders"
            };
            if (dlg.ShowDialog(this) != true)
                return null;
            if(kind=="folders")return dlg.FolderNames.Select(p=>absolute?p:Paths.Store(App.Pref.Root,p)).ToArray();
            return absolute || kind == "root" ? dlg.FolderName : Paths.Store(App.Pref.Root, dlg.FolderName);
        }

        var filter = kind == "audio" ? "Audio|*.mp3;*.flac;*.wav;*.m4a;*.ogg;*.opus;*.aac;*.wma;*.aiff|All files|*.*" : kind == "video" ? "Video|*.mp4;*.m4v;*.mkv;*.webm;*.avi;*.wmv;*.mov;*.mpg;*.mpeg;*.flv;*.ts;*.m2ts|All files|*.*" : kind is "image" or "images" ? "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.avif;*.ico" : kind == "exe" ? "Applications|*.exe" : "All files|*.*";
        var fd = new OpenFileDialog
        {
            Filter = filter,
            Multiselect = kind is "images" or "files"
        };
        if (fd.ShowDialog(this) != true)
            return null;
        var paths = fd.FileNames.Select(p => absolute ? p : Paths.Store(App.Pref.Root, p)).ToArray();
        return kind is "images" or "files" ? paths : (object)paths[0];
    }

    object? ReaderResult(string path, CatalogueItem w)
    {
        var action = App.Pref.MediaAction(w.Type);
        reader = new WebReaderSession(path, action == "Manga reader");
        return new
        {
            reader = new
            {
                id = reader.Id,
                manga = reader.Manga,
                names = reader.Names
            }
        };
    }

    object? OpenAssigned(JsonElement d)
    {
        var w = Find(Text(d, "id"));
        var n = Number(d, "edition", -1);
        if (n < 0 || n >= w.Editions.Count)
            throw new ArgumentException("Select an edition.");
        var edition = w.Editions[n];
        var kind = Text(d, "kind");
        if (kind.Length == 0)
            kind = edition.Targets().FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.Value)).Kind ?? "";
        var ed = edition.Active(kind);
        var mode = Text(d, "mode");
        var root = App.Pref.Root;
        if (mode == "folder")
        {
            var folder = MediaSelection.FolderToOpen(root, ed);
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
            return null;
        }
        if (mode is not ("open" or "preferred"))
            throw new ArgumentException("Unknown opening action.");
        string openPath;
        if (mode == "preferred")
        {
            var target = MediaSelection.Preferred(root, ed);
            if (target.Kind == MediaKind.Executable || target.Kind == MediaKind.Video)
                return Shell(target.Path, ed.Arguments);
            if (target.Kind == MediaKind.Viewer)
                return ReaderResult(target.Path, w);
            openPath = target.Path;
        }
        else
            openPath = Paths.Resolve(root, string.IsNullOrWhiteSpace(ed.Path) ? ed.Folder : ed.Path);

        if (!Directory.Exists(openPath) && !File.Exists(openPath))
            throw new FileNotFoundException("Assigned file or folder not found: " + openPath);
        var external = App.Pref.ExternalApp(w.Type);
        if (external.Length > 0)
        {
            var exe = Paths.Resolve(root, external);
            if (!File.Exists(exe) || !Path.GetExtension(exe).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                throw new FileNotFoundException("Configured application not found: " + exe);
            if (MessageBox.Show(this, "Run configured application?\n" + exe, "Open", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return null;
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            };
            psi.ArgumentList.Add(openPath);
            Process.Start(psi);
            return null;
        }

        var action = App.Pref.MediaAction(w.Type);
        if (kind == "Image" || (kind is not ("Audio" or "Video") && action is "Manga reader" or "Image gallery"))
            return ReaderResult(openPath, w);

        return Shell(openPath, ed.Arguments);
    }

    void SetReaderFullscreen(bool full)
    {
        if (full == readerFull)
            return;
        if (full)
        {
            previousWindowState = WindowState;
            previousWindowStyle = WindowStyle;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            readerFull = true;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = previousWindowStyle;
            WindowState = previousWindowState;
            readerFull = false;
            HideCaptionIcon();
        }
    }

    object? Shell(string path, string args)
    {
        var exe = Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase);
        var executable = exe || new[]
        {
            ".cmd",
            ".bat",
            ".com",
            ".msi",
            ".ps1",
            ".vbs",
            ".js",
            ".wsf",
            ".lnk",
            ".url",
            ".scr",
            ".hta"
        }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
        var arguments = exe && args.Length > 0 ? "\n\nArguments\n" + args : "";
        if (executable && MessageBox.Show(this, "Run this file?\n" + path + arguments,
            "Launch", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return null;
        Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true, WorkingDirectory = Directory.Exists(path) ? path : Path.GetDirectoryName(path)!, Arguments = exe ? args : "" });
        return null;
    }
}
