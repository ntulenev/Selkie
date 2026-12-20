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
/// Named board column with ordered cards.
/// </summary>
/// <param name="Name">
/// Column heading.
/// </param>
/// <param name="Color">
/// Column accent brush.
/// </param>
/// <param name="Cards">
/// Tasks visible in this column.
/// </param>
public sealed record Lane(string Name, string Color, Card[] Cards);
