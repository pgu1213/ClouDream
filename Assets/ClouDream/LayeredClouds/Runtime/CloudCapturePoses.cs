using System;
using UnityEngine;

namespace ClouDream.LayeredClouds
{
    public sealed class CloudCapturePoses : ScriptableObject
    {
        [Serializable]
        public struct Pose
        {
            public string name;
            public Vector3 fieldPosition;
            public Vector2 yawPitch;
            public float verticalFov;

            public void Apply(Camera camera, CloudFieldProfile field)
            {
                Vector3 origin = Vector3.up * field.seaWorldAltitude;
                camera.transform.SetPositionAndRotation(origin + fieldPosition * field.worldUnitsPerShapeUnit,
                    Quaternion.Euler(-yawPitch.y, yawPitch.x, 0));
                camera.fieldOfView = verticalFov;
            }
        }

        public Pose[] views;
        public Vector3 motionOffset = new Vector3(.35f, .04f, .15f);
        public float motionYaw = .55f;
    }
}
