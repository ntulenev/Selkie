using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.App.ViewModels;

/// <summary>
/// Repository link with selection state for the sidebar.
/// </summary>
/// <param name="Project">
/// Registered repository.
/// </param>
/// <param name="Selected">
/// Whether its board is visible.
/// </param>
public sealed record ProjectLink(Project Project, bool Selected);
