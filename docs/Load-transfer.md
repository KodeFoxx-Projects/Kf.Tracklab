# Braking, steering and throttle in TrackLab 0.6

Braking loads the front tyres and unloads the rear. A front tyre can carry more force under load, but part of that force is already braking the car. Easing off the brake frees capacity to turn and helps the rear settle. Too much braking can make the front run wide or let the rear rotate, depending on which axle saturates first.

A little throttle can soften engine braking. Once the tyres push the car forward, normal load moves rearwards. That can steady the rear while reducing front bite. The Clio also spends front grip on propulsion. The other four classes drive the rear, where excess power can overwhelm lateral grip. The throttle needed to maintain speed varies with gear, drag and slope. See [Driver61's pedal trace](https://driver61.com/uni/mid-corner/) and [Stanford's axle loads and friction limits, equations 25–28](https://ddl.stanford.edu/sites/g/files/sbiybj25996/files/media/file/from_the_racetrack_to_the_road_real_time_trajectory_replanning_for_autonomous_driving_0.pdf#page=5).

## What changed in #259

Keyboard and AI previously transferred load from requested acceleration, even while stationary. Pad controls already used a limited force. All three now resolve combined longitudinal and lateral demand per axle first. The delivered longitudinal tyre force times centre-of-mass height divided by wheelbase is the load shifted rearwards. Braking reverses the sign. TrackLab smooths that fraction into the next 120 Hz step and limits front share to 18–82%. Drag and gravity affect speed separately.

The truck has a higher centre of mass relative to its wheelbase than the Formula car (0.254 versus 0.087). Live body pitch and the short impact replay reflect filtered transfer while attached wheels stay on the road. Chassis travel is an artistic approximation. It does not feed back into grip. Saved director clips retain their existing format without pitch.

## Repeat the comparison

Run `dotnet run --project Tests/Racing/RacingTests.csproj -c Release -- --wheel-patches`. The table shows simulated front load share on macOS, preview 127 source `e855b24` versus the #259 change in isolation. Dry flat asphalt, direct inputs, 40% brake held at rest for 0.5 s. Rolling tests start at 36 m/s and apply full brake for 0.35 s with zero or 85% steering demand.

| Class | Stopped, before → after | Straight, after | Turning, before → after |
|---|---:|---:|---:|
| Formula | 52.07 → 45.50% | 61.24% | 61.22 → 56.68% |
| GT | 62.43 → 51.00% | 78.11% | 78.27 → 70.97% |
| Truck | 68.23 → 58.50% | 81.14% | 81.20 → 75.56% |
| Clio Cup | 71.53 → 62.50% | 82.00% | 82.00 → 78.29% |
| M2 CS | 62.00 → 51.60% | 76.28% | 76.33 → 69.79% |

At 55% steering demand the truck moved through 76.07%, 68.36%, 62.27% and 59.44% front share as the test stepped from 90% brake to 20%, coast and 15% throttle. It was still slowing at the last sample. In a separate comparison at 85% steering, reducing brake from 100% to 20% raised measured lateral acceleration from 0.58 to 0.87 g. Exit speeds differ, so this measures the whole manoeuvre. These simulation checks cannot assess controller feel or appearance on either desktop.

## Truck brake cooling in #262

The [FIA ETRC engineer interview](https://goodyearfiaetrc.com/news/insight-fia-etrc-brakes-always-under-pressure) describes a 200 L supply and pedal-triggered spray. TrackLab models one temperature for the four discs. Brake work uses the delivered braking force after the tyre limits and subtracts engine overrun. Wheel slip reduces disc travel. The 36 kJ/°C thermal capacity, airflow, spray and fade rates are game tuning. Spray starts above 165°C, 2 m/s and 8% applied brake. The AI lifts before braking zones at 490°C, returning to normal below 420°C. Brake effectiveness drops progressively from 100% at 560°C to 66% at 800°C. At 20 L the AI requests a pit stop where available. A service refills the tank and leaves residual heat.

The same `--wheel-patches` check brakes from 160 to 60 km/h at 86% pedal twelve times. Each stop starts with fresh tyres and matching speed, with 12 seconds of cooling at 30 m/s between stops. On macOS both first stops took 79.24 m. Stop twelve took 79.42 m with spray (587.7°C, 176.9 L remaining) and 92.76 m with an empty tank (744.7°C). In a separate Zolder Push stint the AI completed twelve laps before requesting water, then left service with 200 L and 206.6°C discs.
