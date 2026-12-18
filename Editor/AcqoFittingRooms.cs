using System;
using UnityEngine;

namespace Acqo.Creator.Editor
{
    // "Try on avatar": the game project owns the avatar, so it registers the fitting room here, the same
    // way it registers accounts. The SDK only asks for it and listens for the result.
    public interface IAcqoFittingRoom
    {
        /// <summary>Opens Play Mode with the built item on the ACQO avatar.</summary>
        void Open(GameObject prefab, AcqoBuildResult build);
    }

    public static class AcqoFittingRooms
    {
        public static IAcqoFittingRoom Current { get; private set; }

        public static void Register(IAcqoFittingRoom room) => Current = room;

        /// <summary>Back in Edit Mode after a fitting: the prefab, and whether the creator saved it.</summary>
        public static event Action<GameObject, bool> Finished;

        public static void RaiseFinished(GameObject prefab, bool saved) => Finished?.Invoke(prefab, saved);
    }
}
