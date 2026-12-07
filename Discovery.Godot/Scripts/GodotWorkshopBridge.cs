using System;
using System.Collections.Generic;
using Discovery.Agents;
using Discovery.Content;
using Discovery.DiscoveryEngine.Evaluation;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.History;
using Discovery.Instruments;
using Discovery.Persistence;
using Discovery.Physics;
using Godot;

namespace Discovery.Godot.Scripts;

/// <summary>
/// Godot 4.7.2 .NET scene presenter binding Workshop.tscn nodes directly
/// to the pure .NET Discovery.* scientific core without duplicating physics equations.
/// </summary>
public partial class GodotWorkshopBridge : Node3D
{
    private readonly PhysicalTruthEngine _physics = new();
    private readonly InstrumentCatalog _instCatalog = new();
    private readonly HistoricalCatalog _historyCatalog = new();
    private readonly ExperimentCatalog _expCatalog = new();
    private HistoryFirewall? _firewall;
    private InstrumentEngine? _instruments;
    private WorldConfig _world = new();
    private double _simTime = 0.0;
    private Node3D? _pivotNode;

    public override void _Ready()
    {
        _firewall = new HistoryFirewall(_historyCatalog);
        _instruments = new InstrumentEngine(_physics, _instCatalog, _firewall);
        _pivotNode = GetNodeOrNull<Node3D>("PendulumPivot");
        GD.Print("Школа открытий: Godot 4.7.2 .NET bridge connected to Discovery.Physics.");
    }

    public override void _Process(double delta)
    {
        _simTime += delta;
        var visual = _physics.ComputeVisualFrame("E01", _simTime,
            new Dictionary<string, double> { ["length"] = 1.0, ["angle"] = 5.0 * Math.PI / 180.0 },
            _world);

        if (_pivotNode is not null)
        {
            _pivotNode.Rotation = new Vector3(0, 0, (float)visual.PrimaryAngleRad);
        }
    }
}
