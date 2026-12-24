namespace Rider.Game.Old;

sealed partial class OldScreen
{
    [Section("Game", 25, "Mouse and keyboard")]
    void Keyboard(int x)
    {
        Tick(x, "Ride a bicycle by keyboard", "Otherwise you walk and run. It is as fast either way.", _wants.KeysRide, () => _wants.KeysRide = P.KeysRide = !_wants.KeysRide);
    }
}
