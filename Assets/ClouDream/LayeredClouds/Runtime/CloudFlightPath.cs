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
            Ascent => 30,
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
                case 2: // Accelerated climb through both limits, turning continuously. Ends just above the crowns.
                    c.transform.SetPositionAndRotation(new Vector3(1300,-5500 + 37000*u,-2450),
                        Quaternion.Euler(Mathf.Lerp(-38,52,u),u*720,0));
                    break;
                case 3: // Fly under the towering cumuli while looking toward the light.
                    c.transform.SetPositionAndRotation(new Vector3(1300 + 2600*u, 17000 - 1000*u,-2450),
                        Quaternion.Euler(-12 + 24*u, 72 + 45*u,0));
                    break;
                case 4: // Slow orbit near the highest crowns.
                    c.transform.SetPositionAndRotation(new Vector3(1300 + 300*u,24500,-2450),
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
                case Core: // Traverse a cumulus of the middle tier, including a dense central stretch.
                    c.transform.SetPositionAndRotation(new Vector3(-7300 + 3000*u, 12125, -3800),
                        Quaternion.Euler(6 - 15*Mathf.Sin(3.14f*u), 90, 0));
                    break;
                case Ascent: // A continuous, uncut climb from the sea through every tier. The last
                             // seconds tip down to overlook the clouds just above the crowns.
                    float v = Mathf.SmoothStep(0, 1, u), arc = Mathf.Sin(Mathf.PI*u);
                    c.transform.SetPositionAndRotation(
                        new Vector3(3700 - 9900*v, 750 + 30750*u, 2400 + 3000*arc),
                        Quaternion.Euler(
                            -14 + 25*v + 10*Mathf.Sin(u*12) + 40*Mathf.SmoothStep(0, 1, (u-.8f)/.2f),
                            235 + 69*Mathf.SmoothStep(0, 1, (u-.35f)/.34f) - 10*arc,
                            -3*Mathf.Sin(u*2*Mathf.PI)));
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(route));
            }
        }
    }
}
