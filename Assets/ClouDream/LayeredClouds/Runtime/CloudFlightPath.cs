using System;
using UnityEngine;

namespace ClouDream.LayeredClouds
{
    // One trajectory for interactive preview, render comparisons and player timings.
    public static class CloudFlightPath
    {
        public const int Surf = 5, Core = 6, Ascent = 7, Count = 8;
        public static float Duration(int route) => route switch
        {
            Surf => 20,
            Ascent => 96,
            _ => 10
        };

        public static float TimeOfDay(int route) => route switch
        {
            0 or 3 or Surf or Core or Ascent => 1,
            4 => 2,
            _ => 0
        };

        public static void Pose(Camera c, int route, float u)
        {
            u = Mathf.Clamp01(u);
            c.fieldOfView = route == 1 ? 38.45f : 58;
            switch (route)
            {
                case 0: // 221 m/s along the bank, traversing its rim.
                    c.transform.SetPositionAndRotation(new Vector3(-500 + 2200*u, 4300 + 350*Mathf.Sin(2.8f*u), 2400 + 300*u),
                        Quaternion.Euler(7 + 6*Mathf.Sin(1.8f*u),82 + 22*Mathf.Sin(1.6f*u),0));
                    break;
                case 1: // 85 m/s ascent over a low deck.
                    c.transform.SetPositionAndRotation(new Vector3(37,144 + 850*u,0), Quaternion.Euler(4 + u*16, 48*u,0));
                    break;
                case 2: // Accelerated climb through both limits, turning continuously.
                    c.transform.SetPositionAndRotation(new Vector3(1300,-5500 + 132000*u,-2450),
                        Quaternion.Euler(Mathf.Lerp(-38,52,u),u*720,0));
                    break;
                case 3: // Fly below the high canopy while looking toward the light.
                    c.transform.SetPositionAndRotation(new Vector3(1300 + 2600*u, 77000 - 1000*u,-2450),
                        Quaternion.Euler(-12 + 24*u, 72 + 45*u,0));
                    break;
                case 4: // Slow orbit near the highest banks.
                    c.transform.SetPositionAndRotation(new Vector3(1300 + 300*u,110000,-2450),
                        Quaternion.Euler(25,32 + 120*u,0));
                    break;
                case Surf: // Bank to follow the wall after emerging from the mist.
                    float seconds = u * Duration(Surf);
                    float turn = Mathf.Max(0, seconds - 7);
                    float bank = Mathf.SmoothStep(0, 1, turn / 11);
                    float lift = Mathf.Max(0, seconds - 11.5f);
                    // Smoothly climb back into a break in the bank while easing out of the roll.
                    float rise = lift * lift * (1.55f - .55f * lift / 8.5f);
                    float x = -500 + 220*seconds - 3.5f*turn*turn + 7 * rise;
                    float y = 4300 + 350*Mathf.Sin(.28f*seconds) - 65*turn*bank + 13*rise;
                    float z = 2400 + 30*seconds - 10.7f*turn*turn + 6*rise;
                    float pitch = 7 + 6*Mathf.Sin(.18f*seconds) + 13*Mathf.Sin(Mathf.PI*bank) - 11*bank - 8*Mathf.SmoothStep(0,1,(seconds-12)/5);
                    float yaw = 82 + 22*Mathf.Sin(Mathf.Min(1.57f, .16f*seconds)) + 52*bank;
                    c.transform.SetPositionAndRotation(new Vector3(x,y,z),
                        Quaternion.Euler(pitch, yaw, -7*Mathf.Sin(Mathf.PI*bank)));
                    break;
                case Core: // Traverse a thunderhead, including a dense central stretch.
                    c.transform.SetPositionAndRotation(new Vector3(-1275 + 3000*u, 26925, -4350),
                        Quaternion.Euler(6 - 15*Mathf.Sin(3.14f*u), 90, 0));
                    break;
                case Ascent: // A continuous, uncut climb from the sea to above the crown.
                    float angle = 120 + 44*Mathf.Sin(4.6f*u) + 49*u;
                    float radius = 11200 + 1500*Mathf.Sin(12.5f*u);
                    var eye = new Vector3(6400 - radius*Mathf.Sin(angle*Mathf.Deg2Rad),
                        Mathf.Lerp(750, 126500, u), -7500 - radius*Mathf.Cos(angle*Mathf.Deg2Rad));
                    float tilt = Mathf.SmoothStep(-13, 7, u) - 12*Mathf.Sin(u*12)
                        + 18*Mathf.SmoothStep(0, 1, (u-.87f)/.13f);
                    c.transform.SetPositionAndRotation(eye, Quaternion.Euler(tilt,
                        angle + 8*Mathf.Sin(u*17), -4*Mathf.Sin(u*9)*Mathf.Clamp01((1-u)*12)));
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(route));
            }
        }
    }
}
