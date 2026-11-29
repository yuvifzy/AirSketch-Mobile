using AirSketch.Sim.Core;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Converts a screen-space pointer position into a map coordinate (cells).
    /// Shared by 2D top-down and AR table modes (Blueprint §4.2).
    /// </summary>
    public interface IPointerToMap
    {
        bool TryGetMapPoint(Vector2 screenPos, out Vec2 mapPoint);
    }
}
