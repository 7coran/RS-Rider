namespace Rider.Game.Old;

sealed partial class OldScreen
{
    [Section("Game", 25, "Mouse and keyboard")]
    void Keyboard(int x)
    {
        Pick(x, "W, A, S and D", "Walk freely: anywhere there is room, off the roads too, and the arrows or the middle mouse button turn the view. Follow the roads: W goes, A and D steer. A click leads you there either way.", ["Walk freely", "Follow the roads"], _wants.KeysFree ? 0 : 1, 130, i => _wants.KeysFree = P.KeysFree = i == 0);
        Tick(x, "Show the way", "Strokes on the road, a light over the goal, the arrow on the map and the green sign. Off, you find it all yourself.", !_wants.Unguided, () => _wants.Unguided = P.Unguided = !_wants.Unguided);
        Tick(x, "Ride a bicycle by keyboard", "Otherwise you walk and run. It is as fast either way.", _wants.KeysRide, () => _wants.KeysRide = P.KeysRide = !_wants.KeysRide);
    }
}
