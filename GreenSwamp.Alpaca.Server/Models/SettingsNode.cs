/* Copyright(C) 2025-2026 Andy Watson (andrew.w.watson@btinternet.com)

   This program is free software: you can redistribute it and/or modify
   it under the terms of the GNU General Public License as published
   by the Free Software Foundation, either version 3 of the License, or
   (at your option) any later version.

   This program is distributed in the hope that it will be useful,
   but WITHOUT ANY WARRANTY; without even the implied warranty of
   MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
   GNU General Public License for more details.

   You should have received a copy of the GNU General Public License
   along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

namespace GreenSwamp.Alpaca.Server.Models;

/// <summary>Which backing settings object owns this node.</summary>
public enum SettingsNodeSource { Observatory, ServerConfig, Monitor, Device }

/// <summary>Tree depth of a node.</summary>
public enum SettingsNodeLevel { Root, Section, Group }

/// <summary>
/// View-model for a single node in the Settings Explorer tree.
/// Branch nodes (Root / Section) are not editable — they expand/collapse only.
/// Leaf (Group) nodes represent an editable group of settings.
/// </summary>
public class SettingsNode
{
    /// <summary>Text shown in the tree item.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>MudBlazor icon string for this node.</summary>
    public string Icon { get; init; } = string.Empty;

    /// <summary>
    /// Tooltip / hover text drawn from the Description field of the Settings Reference.
    /// Shown as a MudTooltip on the tree item.
    /// </summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Depth within the tree hierarchy.</summary>
    public SettingsNodeLevel Level { get; init; }

    /// <summary>Which settings backing object this node belongs to.</summary>
    public SettingsNodeSource Source { get; init; }

    /// <summary>
    /// Device number when Source == Device; -1 for all non-device nodes.
    /// </summary>
    public int DeviceNumber { get; init; } = -1;

    /// <summary>
    /// Observatory Id (GUID string) when Source == Observatory and Level == Group.
    /// Empty for all non-observatory leaf nodes.
    /// </summary>
    public string ObservatoryId { get; init; } = string.Empty;

    /// <summary>
    /// Matches the Group column in SETTINGS-REFERENCE.md.
    /// Used as a key to load the correct sub-component editor.
    /// </summary>
    public string GroupKey { get; init; } = string.Empty;

    /// <summary>Child nodes (sections contain groups; root contains sections).</summary>
    public List<SettingsNode> Children { get; init; } = [];

    /// <summary>True when the working copy for this group differs from the saved original.</summary>
    public bool IsDirty { get; set; }
}
