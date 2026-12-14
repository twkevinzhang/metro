using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main : Node3D
{
    public override void _Ready()
    {
        GD.Print("opencity boot");
    }
}
