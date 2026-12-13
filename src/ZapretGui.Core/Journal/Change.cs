using System.Text.Json.Serialization;

namespace ZapretGui.Core.Journal;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(DefenderExclusionAdded), "defender")]
[JsonDerivedType(typeof(ServiceCreated), "service")]
[JsonDerivedType(typeof(WinDivertUsed), "windivert")]
[JsonDerivedType(typeof(DnsChanged), "dns")]
[JsonDerivedType(typeof(FilesCreated), "files")]
public abstract record Change;

public record DefenderExclusionAdded(string Path) : Change;

public record ServiceCreated(string Name) : Change;

public record WinDivertUsed : Change;

public record DnsChanged(string InterfaceGuid, int IfIndex, bool WasDhcp, string[] PreviousV4, string[] PreviousV6, string Name = "") : Change;

public record FilesCreated(string Root) : Change;
