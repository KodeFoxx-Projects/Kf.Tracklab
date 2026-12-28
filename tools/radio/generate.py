"""Rebuild the six prerecorded radio voices from the repository root.

    python3 -m venv .tools/radio-venv
    .tools/radio-venv/bin/python -m pip install piper-tts==1.4.1 onnxruntime==1.19.2 numpy==2.0.2 scipy==1.13.1
    .tools/radio-venv/bin/python tools/radio/generate.py --download

Use --voice EngineerB --voice EngineerK to rebuild just the new speakers.
Use --cooling-only for the truck brake and spray water calls.
Use --rubber-only for the wet and dry line advice.

Tested with Python 3.9.6 on Apple silicon. Omit --download to work offline
with cached models. Synthesis is local. Regenerate the audio and its matching
sample index together, since ONNX results can vary between platforms.
"""

import argparse
import hashlib
import io
import json
from pathlib import Path
import subprocess
import wave

import numpy as np
import onnxruntime as ort
from piper import PiperVoice, SynthesisConfig
from piper.config import PiperConfig
from scipy.signal import resample_poly

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / ".tools/radio"
OUTPUT = ROOT / "Assets/Radio"
RATE = 16000
REVISION = "58a8b9408e89ae616f72cdef2df05ebce43aa58d"
MODELS = {
    "EngineerGP": (
        "en_GB-vctk-medium",
        "fc3d92d266b1a6c03af2a38215e0eee430ca7fb360f641d7c3dcb17c7670c0f3",
        "8cc5a7678bf893c35cb6fde5d0812fb7e2b63e1eef54db250afd525277471f2d",
    ),
    "Engineer": (
        "en_US-john-medium",
        "789c6c875726e627ddee93d51d8727859abe9c091c3d141591f4b83c2072e988",
        "af60f177b6b550f3d7a302720c0fb89e7f94a82b5dca464775ef63b1c69ba09a",
    ),
    "EngineerF": (
        "en_GB-cori-high",
        "470b4dd634c98f8a4850d7626ffc3dfc90774628eeef6605a6dd8f88f30a5903",
        "9e7fb5b5671612c22f3c81cbe46c1ae87b031a4632bcb509e499dad6f1e2adec",
    ),
    "EngineerB": (
        "en_US-bryce-medium",
        "dc9caa6c313199ffb5ac698b6e542fa6cba388aeaf2731e25262e33b9810aef1",
        "7ceb1bc4af6d4e41b6d1edbb86c67e91e01eaa71f66db4cd0ae92ac704d415be",
    ),
    "EngineerK": (
        "en_US-kristin-medium",
        "5849957f929cbf720c258f8458692d6103fff2f0e3d3b19c8259474bb06a18d4",
        "5681426d4aead22195de70531eeeeddb46493cfaffc5764b2ea3db73428b651c",
    ),
}

MODELS["EngineerGPF"] = MODELS["EngineerGP"]
SPEAKERS = {"EngineerGP": "p226", "EngineerGPF": "p225"}

UNITS = ("zero one two three four five six seven eight nine ten eleven twelve "
         "thirteen fourteen fifteen sixteen seventeen eighteen nineteen").split()
TENS = ["twenty", "thirty", "forty", "fifty"]


def number(n):
    if n < 20:
        return UNITS[n]
    return TENS[n // 10 - 2] + ("-" + UNITS[n % 10] if n % 10 else "")


LINES = {
    **{str(i): number(i).capitalize() + "." for i in range(60)},
    "point": "Point.",
    "minus": "Minus.",
    "seconds": "Seconds.",
}

# First take keeps the original cue ID so gallery probes and previous
# timing scripts still work. Add variations here, including the subtitle.
DIALOGUE = {
    # Timing headers are followed by the measured clock in the same transmission.
    "lapbest": ["Personal best. Great lap!", "New personal best,", "You've beaten your best,"],
    "sessionbest": ["Fastest lap this session,", "Quickest lap of the session,", "That's our fastest lap this run,"],
    "firsttime": ["First official time,", "First lap on the board,", "That's our first timed lap,"],
    "firstrecord": ["First timed lap, personal best!", "Straight to a personal best,", "First lap on the board, new best!"],
    "laptime": ["Your lap time was,", "We clocked you at,", "That lap was,"],
    "closetime": ["Within a tenth of your best,", "Less than a tenth off,", "Very close to your best,"],
    "offpace": ["Off your best that lap,", "A little time to find,", "Slower than your best,"],
    "practice": ["Warm-up lap,", "Practice lap time,", "That warm-up lap was,"],
    "sector1": ["Sector one,", "First sector,", "Your first split,"],
    "sector2": ["Sector two,", "Middle sector,", "Your second split,"],
    "sector3": ["Sector three,", "Final sector,", "Your last split,"],
    "strong1": ["Good first sector,", "Sector one looks strong,", "Quicker in sector one,"],
    "strong2": ["Good middle sector,", "Nice work in sector two,", "Quicker in sector two,"],
    "strong3": ["Good final sector,", "Nice work in sector three,", "Quicker in sector three,"],
    "slow1": ["Lost time in sector one,", "Slower first sector,", "We gave up time in sector one,"],
    "slow2": ["Lost time in sector two,", "Slower middle sector,", "We gave up time in sector two,"],
    "slow3": ["Lost time in sector three,", "Slower final sector,", "We gave up time in sector three,"],
    "training1": ["Practice, sector one,", "Warm-up, first split,", "First practice split,"],
    "training2": ["Practice, sector two,", "Warm-up, second split,", "Middle practice sector,"],
    "training3": ["Practice, sector three,", "Warm-up, final split,", "Last practice sector,"],
    "lost": ["We lost,", "Slower by,", "We gave up,"],
    "gained": ["We gained,", "Faster by,", "We found,"],
    "quicker": ["That's quicker.", "Good pace.", "Nicely done."],
    "asktime": ["What was that lap?", "Lap time, please.", "What time did I do?"],
    "askpace": ["How's the pace?", "Where are we on time?", "Can I get a time check?"],
    "thanks": ["Yes! Great work, guys.", "Thanks, everyone!", "Yes! That felt good."],
    "banked": ["Copy. One in the bank.", "Okay, that's our reference.", "Got it. Let's keep going."],
    "heard": ["Got it, thanks.", "Roger that.", "Okay, understood."],
    "onit": ["I'll work on that.", "Copy. There's more in it.", "Okay, I'm on it."],
    "startlap": ["This one's timed. Make it count.", "You're on a flying lap now.", "Here we go. The clock's running."],

    # Driver and engineer share the same inventory regardless of chosen voice.
    "check": ["Radio check. How do you read me?", "Can you hear me okay?", "Radio check. Do you copy?"],
    "readback": ["Loud and clear.", "Five by five. Radio's good.", "I read you. Let's go."],
    "go": ["Pit lane open, go!", "You're clear to go.", "Go ahead. Pit lane is open."],
    "box": ["Box, box! Come back in this lap.", "Box this lap. Box this lap.", "Bring it in this lap, please."],
    "copy": ["Copy. Coming in.", "Box this lap. Understood.", "Understood. Heading for the pits."],
    "checkdriver": ["Are you okay? Let us know you're okay.", "Are you all right? Talk to me.", "Please confirm you're okay."],
    "red": ["Red flag! Red flag! Stop the car!", "Session stopped. Red flag.", "Stop the car. We have a red flag."],
    "wheel": ["We've lost a wheel.", "One wheel's gone.", "We've got a wheel off the car."],
    "puncture": ["Puncture, take it easy and box.", "Flat tyre. Box this lap.", "You've got a puncture. Bring it in."],
    "damage": ["We've got damage. Bring it back in.", "Car's damaged. Box this lap.", "Box for repairs. Take it easy."],
    "service": ["Hold position. Changing tyres.", "Stay there. New tyres going on.", "Changing tyres. Stand by."],
    "repair": ["Repairs under way. Stand by.", "Hold position. We're fixing the car.", "We're working on the damage."],
    "ready": ["Car ready.", "You're good to go.", "All set. Car's ready."],
    "final": ["Final lap. Box after the flag.", "Last lap. Box after the flag.", "One more lap. Then bring it in."],
    "finish": ["Chequered flag, good job, bring it home.", "That's the flag. Bring it back.", "Chequered flag. Box this lap."],
    "yellow": ["Yellow flag. Slow down.", "Yellow flag. Ease off.", "Slow down. We've got a yellow."],
    "double": ["Double yellow, be ready to stop.", "Double yellows. Slow right down.", "Prepare to stop. Double yellow."],
    "green": ["Green flag. Track is clear.", "Track clear. Green flag.", "Back to green. All clear."],
    "limits": ["Track limits. This lap will not count.", "Lap deleted. Track limits.", "Track limits. We've lost this lap."],
    "heat": ["Tyres are hot. Look after them.", "Tyre temperatures are high. Back off.", "We've got hot tyres. Cool them down."],
    "recovery": ["Recovery is on the way.", "We're sending a recovery truck.", "Hold tight. Recovery is coming."],
    "tow": ["Press R to return to the pits.", "Press R for recovery.", "Use the R key to return to the garage."],
    "black": ["Black flag, return to the pits.", "Black flag. Box now.", "Bring it straight in. Black flag."],
    "okay": ["I'm okay, the car is finished.", "I'm all right. Car's done.", "I'm fine, but I've lost a wheel."],
    "assist": ["I need recovery. I can't drive it back.", "I'm okay. I'll need a tow.", "All good here. Send the truck."],
    "loaded": ["Car secured. We're heading back to the garage.", "Car loaded. Heading for the pits.", "We're on the truck. Back to the garage."],
    "pitready": ["Back in the garage. Ready when you are.", "We're back in the pits. All set.", "Back at the garage. Ready to go."],

    "paceplan": ["Back to the run plan.", "Resume the original pace.", "Let's get back on plan."],
    "pacepush": ["Push now. Use the tyres.", "Let's go. Push this lap.", "Time to push. Pick up the pace."],
    "pacequali": ["Qualifying pace. Give it everything.", "Qualifying mode. Maximum attack.", "Go for a time. Qualifying pace."],
    "pacenext": ["Get a gap. Qualifying lap next time around.", "Prepare the tyres. Push next lap.", "Next lap is qualifying. Build a gap."],
    "pacecare": ["Back off a little. Look after the tyres.", "Ease off. Look after those tyres.", "Let's save the tyres. Back off."],
    "understood": ["Copy that.", "Okay. Back on plan.", "Understood. Original pace."],
    "pushing": ["Understood. Pushing now.", "Copy. Picking up the pace.", "Okay. Going for a time."],
    "building": ["Copy. Getting the tyres ready.", "Understood. Preparing for the next lap.", "Okay. Push next lap."],
    "manage": ["Copy. Managing the tyres.", "Understood. I'll save the tyres.", "Okay. Backing off."],
    "asktyres": ["How are my tyre temperatures?", "How are the tyres looking?", "Can I get a tyre check?"],
    "window": ["Temperatures are in the window.", "All good on tyre temperatures.", "Tyres are up to temperature."],
    "cold": ["Still a little cold. Keep building temperature.", "Tyres are cold. Take it steady.", "Let's get more heat in the tyres."],
    "cooldown": ["Copy. I'll cool them down.", "Understood. I'll look after them.", "Okay. I'll let them cool."],
    "linecoach": ["Brake a little earlier. Bring it back to the apex.", "Ease off on entry. Aim for the apex.", "Try an earlier brake point. Keep the line tidy."],
    "linecopy": ["Copy. Braking a bit earlier.", "Okay. I'll tidy that up.", "Understood. Taking a little less in."],
    "tempsdown": ["Temperatures coming down. That's better.", "Tyres are cooling off.", "That's better. Temperatures are down."],
}

# Separate bank so the shipped timing readings and their offsets stay intact.
EXCHANGES = {
    "prepare": ["Let's put a little heat in the tyres.", "Build the temperatures on the way round.", "Work the tyres on the straights.", "Gently now. Bring the tyres in."],
    "prepdriver": ["Okay, working on it.", "Copy. Warming them up.", "They're coming in now.", "Yeah, building temperature."],
    "tyrehold": ["Hold that push. Cool the tyres first.", "We've got time. Let the tyres cool.", "Too hot for a push. Back it off.", "Take a breather. We'll go again when they cool."],
    "holdreply": ["Okay, I'll back out.", "Copy. Cooling them down.", "Right, taking it easy.", "Understood. I'll wait for the call."],
    "reference": ["Let's get a baseline through here.", "Stay on the usual line this time.", "Give me a clean run for comparison.", "Take your normal line through here."],
    "lateapex": ["Turn a touch later. Aim for a late apex.", "Hold it out a bit longer before you turn.", "Try a later apex this time.", "Be patient on the way in. Late apex."],
    "wideentry": ["Use a little more road on entry.", "Take a wider approach here.", "Open up the entry a bit.", "Stay wide before you turn in."],
    "compromise": ["Give up the first apex for a better exit.", "Sacrifice the first one. Set up the second.", "Think about the exit. Easy through the first part.", "Leave room for the second apex."],
    "tryline": ["Yep, I'll give that a go.", "Got it. Let's try that.", "Okay, I'll try your line.", "Copy. Let's see how it feels."],
    "linewin": ["That's better on the exit. Keep that line.", "Good gain there. Let's use that one.", "That's quicker again. Stick with it.", "We're gaining time there. Keep doing that."],
    "lineback": ["The old line was quicker.", "That cost us time. Go back to the original.", "No gain on that run. Use the usual line.", "We lost a little there. Back to the old line."],
    "boxdamage": ["I've got damage. Can we box?", "Can you get me in? Something feels wrong.", "I'm bringing it in. Can you have a look?", "The car's not right. I need to pit."],
    "park": ["Find a safe place and stop the car.", "Pull off when it's safe. We'll send the truck.", "Park it up safely. We're done.", "Stop the car somewhere safe. We'll come and get you."],
    "parkreply": ["Copy. I'm pulling over.", "Okay, I'll park it.", "Understood. Send the truck.", "Right. Stopping now."],
    "suspension": ["Suspension's gone. I can't carry on.", "I think the suspension's broken. I need the truck.", "Something's snapped. I can't drive it back.", "Suspension damage. I'll need recovery."],
    "wheelgone": ["I've lost a wheel. I'm okay.", "Wheel's come off. Send the truck.", "I'm okay, but there's a wheel missing.", "Lost a wheel. I can't drive it back."],
    "stintplan": ["Run plan updated. We'll count you down.", "That's the new plan. I'll call you in.", "We've changed the programme. Stand by for the box call.", "Stay out for now. I'll tell you when to box."],
    "stintreply": ["Okay, let me know when.", "Copy. Waiting for your call.", "Got it. Staying out.", "Understood. Keep me posted."],
    "finishlater": ["Wait until we're on track.", "We'll finish once we're out there.", "Let's get out on track first.", "We need to be on circuit for that."],
}
COACHING = {
    "slipcorner": ["Watch the rear on exit at turn", "You're sliding on the way out of turn", "Let's clean up the exit of turn", "We're losing traction out of turn"],
    "hotcorner": ["We're heating the tyres in turn", "Mind the surface temperature in turn", "You're asking too much of the fronts in turn", "We're building too much heat in turn"],
    "softpush": ["Stay on the push. Feed the power in gently.", "Keep pushing. Squeeze the throttle on exit.", "Still pushing. Straighten the wheel before you go.", "Keep the pace up. A little less throttle until you're straight."],
    "unsure": ["I'm trying. I can't get the grip.", "I'm struggling there. What else can I do?", "I don't know how to keep it tidy there.", "It's still sliding. Any ideas?"],
    "rephrase": ["Try braking a touch earlier. Let it roll.", "Ease it in, then unwind the lock.", "Go in a little slower. Focus on the exit.", "Try less steering. Give the front tyres a break."],
    "better": ["That's better. You've kept the speed.", "Nice job. Less sliding there.", "That's smoother. Keep doing that.", "Good work. More grip this time."],
    "tyreask": ["These tyres are gone. Can I box?", "Can we stop for fresh tyres?", "I've got no grip. Can I come in?", "Can we change tyres this lap?"],
    "tyrebox": ["Box this lap for fresh tyres.", "Come in. We'll change the tyres.", "Box now. New tyres are ready.", "Bring it in for another set."],
    "fuelask": ["Can I come in for fuel?", "I'm running low. Can we box?", "How about a fuel stop?", "Can we put some more fuel in?"],
    "fuelbox": ["Box this lap for fuel.", "Come in. We'll top you up.", "Fuel's getting low. Bring it in.", "Pit this lap. Time to refuel."],
    "stintlaps": ["Timed lap count,", "Number of flying laps,", "Timed laps to run,", "Target lap count,"],
}
IMPACT = {
    "impactcheck": ["That was a big hit. Can you confirm you're okay?", "Talk to me. Are you all right?", "We're here. Can you hear me?", "Are you okay? That looked heavy.", "Can you give me a radio check?", "Let me know you're all right."],
    "impactreply": ["Yeah, I'm okay. Sorry about that.", "Damn, that was a heavy one. I'm fine.", "Fuck, that was a heavy one. I'm okay.", "Yeah, I'm here. I'm all right.", "I'm okay. Just give me a second.", "I'm fine. Sorry, everyone."],
    "flatbed": ["We've called the flatbed. It's on the way.", "We're sending a truck for the car.", "Copy. Recovery's coming to you.", "The truck is on its way.", "We've got a flatbed coming."],
    "takecare": ["Take your time. The car can wait.", "Glad you're okay. That's what matters.", "Don't worry about the car. We'll sort it.", "Good to hear your voice. Take it easy.", "No rush. Look after yourself."],
    "carecopy": ["Thanks. Appreciate it.", "Yeah. Thanks for checking.", "Okay, thanks. See you back there.", "Copy. Thanks, everyone.", "Understood. See you in the garage."],
    "secured": ["Car's strapped down. Back to the pits.", "That's the car loaded. We're heading back.", "All secure. We'll see you in the garage.", "Car's on the flatbed now. We're rolling."],
    "garagecheck": ["We're back. Take a moment.", "Back in the garage. How do you feel?", "We're home. The crew will take it from here.", "Car's back. We'll have a look."],
}
FLAGS = {
    "yellow1": ["Yellow flag in sector one. Ease off.", "Sector one, yellow. Slow down.", "We've got a yellow in the first sector.", "Yellow in sector one. Watch your speed."],
    "yellow2": ["Yellow flag in sector two. Back off.", "Sector two, yellow. Take it easy.", "Watch out. Yellow in the middle sector.", "Slow down. Sector two is yellow."],
    "yellow3": ["Yellow in the final sector. Slow down.", "Sector three, yellow flag. Ease off.", "Careful. Yellow in sector three.", "Back off. We've got a yellow in sector three."],
    "double1": ["Double yellow, sector one. Be ready to stop.", "Sector one, double yellows. Slow right down.", "Double yellows in the first sector. Watch out.", "Slow down now. Double yellow in sector one."],
    "double2": ["Double yellow, sector two. Slow right down.", "Sector two, double yellows. Prepare to stop.", "Watch it. Double yellows in the middle sector.", "Slow down now. Sector two, double yellow."],
    "double3": ["Double yellows in sector three. Be ready to stop.", "Sector three, double yellow. Slow down now.", "Slow right down. Double yellow in the final sector.", "Double yellow, sector three. Prepare to stop."],
    "clearagain": ["Green flag, green flag. All clear.", "Track clear. Green, green.", "Green flag. Back to racing speed.", "Green, green. The track is clear.", "All clear now. Green flag."],
}
TECHNIQUE = {
    "turnname": ["Turn", "For turn", "Coming up, turn"],
    "vline": ["Try a V. Brake straight, rotate late, then drive.",
              "Try a V line. Turn late and straighten the exit.",
              "Square it off. Brake straight, then turn and drive."],
    "vproved": ["The V line tested quicker. Rotate late.",
                "The V worked here. Turn late and unwind.",
                "We gained with a V. Focus on exit speed."],
    "flowline": ["Keep it flowing. Use one smooth arc.",
                 "Try a rounder line. Carry speed through.",
                 "Let it flow. Try a wider arc."],
    "pastdrive": ["Your saved line was faster. Try it again.",
                  "You gained here before. Follow your saved line.",
                  "Try your quicker line. Watch the split."],
    "pastexit": ["You found speed on exit. Unwind earlier.",
                 "Your saved exit was quicker. Open the wheel.",
                 "You carried more speed out. Try that exit again."],
    "pastslow": ["You gained with a slower entry. Try it again.",
                 "Your quicker run started slower. Ease in.",
                 "You went in slower and gained time. Repeat that."],
    "sendline": ["I've sent the driver's faster line. Try it.",
                 "Use the driver's saved line. Check the split.",
                 "Try the driver's quicker run. Let's compare."],
    "sendexit": ["The driver got a faster exit. Try that line.",
                 "Try the driver's line. It gained speed on exit.",
                 "The driver found exit speed here. Try it."],
    "aiexit": ["The AI exited faster. Try unwinding earlier.",
               "The AI carried more speed out. Open the wheel.",
               "Try the AI exit. Straighten the car sooner."],
    "aibrake": ["The AI went in slower and gained. Ease in.",
                "Try the slower AI entry. It saved time.",
                "The AI gained with less entry speed. Try it."],
    "aiflow": ["The AI carried more mid-corner speed. Try a wider arc.",
               "Try the AI line. Keep your speed through the middle.",
               "The AI was faster at the apex. Try a smoother arc."],
    "airef": ["Try the recorded AI line. Watch your exit speed.",
              "Use the AI run as a guide. Compare the exit.",
              "Match the AI line and check your split."],
}
FORECAST = {
    "rainsoon": ["Rain expected shortly. Watch the grip.",
                 "We're expecting rain. Check the first drops.",
                 "Rain on the way. Mind the kerbs.",
                 "Shower coming. Be ready for a change."],
    "stormsoon": ["Heavy rain coming. Get ready to box.",
                  "Expect heavy rain. We'll need the wets.",
                  "Heavy shower ahead. Prepare for wets.",
                  "Heavy rain due shortly. Think about a stop."],
    "boxwet": ["Box for wets. There's too much water.",
               "Come in for wet tyres. It's getting slippery.",
               "We recommend a stop for wets.",
               "Box this lap. We need the wet tyres."],
    "boxinter": ["Box for intermediates. The track is damp.",
                 "Come in for inters. There's enough water.",
                 "Intermediates now. We recommend a stop.",
                 "Time for inters. Box this lap."],
    "boxdry": ["Box for dry tyres. The line's ready.",
               "We recommend a stop for dry tyres.",
               "Come in for slicks. The track's dry.",
               "Time to switch to dry tyres. Box this lap."],
}
WEATHER = {
    "raineasing": ["Rain's easing. Watch the wet patches.",
                   "Rain's letting up. Still slippery out there.",
                   "Less rain now. Give it time to drain.",
                   "It's easing off. Mind the standing water."],
    "rainreturn": ["Rain's picking up. Brake a little earlier.",
                   "More rain coming. Give yourself room.",
                   "Rain again. Be gentle on the brakes.",
                   "It's getting wetter. Watch your braking."],
    "dryingline": ["There's a drier line. Stay on it.",
                   "Less water in the wheel tracks. Use them.",
                   "The line's drying. Keep it tidy.",
                   "Follow the drier strip. Easy on the power."],
    "standingwater": ["Standing water. Keep the steering smooth.",
                      "Mind the puddles. Easy on the throttle.",
                      "There's water on the track. Be smooth.",
                      "Watch the standing water. No sudden inputs."],
    "drysurface": ["Track's dry now. Check your tyres.",
                   "We're dry now. Watch tyre temperatures.",
                   "Dry track. How are those tyres?",
                   "It's dried out. Keep an eye on tyre wear."],
}
LESSONS = {
    "linesaved": ["I've marked that line. We'll check it on the next run.",
                  "We've got that one. Let's see how it compares.",
                  "Line saved. I'll pass it on to the team.",
                  "We've got the data through there. We'll take a look."],
    "linegain": ["Nice exit. You gained time there.",
                 "That was quicker. I'll pass it on to the team.",
                 "Good line through there. You've found some time.",
                 "That's a better split. Nicely done."],
    "linkgain": ["That first apex set you up nicely. Quicker through both.",
                 "Nice work. You gained time through that whole section.",
                 "Good rhythm through there. That's quicker overall.",
                 "That sequence was faster. I'll pass it on."],
    "lineadopt": ["We've tested your line. Our driver's using it now.",
                  "Your line was quicker in the test. We're keeping it.",
                  "The team's taken your line on board. Good work.",
                  "We've switched to your line. Nice job."],
}
DIAGNOSTICS = {
    "inspectcar": ["Can you check the car? That was a hit.",
                   "How's the car looking on the data?",
                   "Something feels off. Can you have a look?",
                   "Check for damage, please. What can you see?"],
    "aerofront": ["Front downforce is down. Brake early and box.",
                  "We've lost front grip. Easy on entry. Box this lap.",
                  "Front aero damage. Slow it down before turn in. Box.",
                  "You'll feel understeer. Brake sooner and come in."],
    "aerorear": ["We've lost rear downforce. Gentle on the power. Box.",
                 "Rear aero damage. Watch the back end and box.",
                 "The rear's light. Smooth inputs all the way back.",
                 "Rear grip is down. Take it easy on exit and come in."],
    "checkbody": ["We've got body damage. Bring it back for repairs.",
                  "We see the damage. Stay off the kerbs and box.",
                  "There's damage to the bodywork. Box this lap.",
                  "We've checked. Bring it in, we'll fix the bodywork."],
    "cooling": ["Water temperature's climbing. Lift early and box.",
                "We're running hot. Short shift and bring it in.",
                "Coolant's getting hot. Back off and box this lap.",
                "We're losing cooling. Lift and coast back to the pits."],
    "coolcopy": ["Copy, taking it easy now.", "Yeah, I see it. Backing off.",
                 "Understood, I'll short shift.", "Okay, lifting early."],
}
SERVICE = {
    "pitentry": ["Pit lane. Watch your speed.", "Easy into the box.", "Pit entry. Keep it slow."],
    "pithold": ["Hold position.", "Stay still.", "Hold it there."],
    "pitwheels": ["Changing wheels.", "New tyres going on.", "Changing tyres."],
    "pitrepair": ["Still on repairs.", "Fixing the damage.", "More time for repairs."],
    "pitwait": ["Wait for green.", "Hold for release.", "Stand by. Hold it."],
    "pitgo": ["Go, go, go!", "Green! Go, go, go!", "Clear! Go, go, go!"],
}
COOLING = {
    "brakehot": ["Brakes hot, lift and coast.", "Hot discs, lift early.", "Brakes too hot, coast in."],
    "spraylow": ["Brake water low, box soon.", "Low on spray, box this lap.", "Pit for brake water soon."],
    "brakeclear": ["Brakes back in range.", "Disc temps look good.", "Brakes cool again."],
    "sprayout": ["No brake water, box now.", "Spray tank empty, box.", "Out of spray, pit now."],
}
RUBBER = {
    "offrubber": ["Wet rubber, try a little wider.", "Try just outside the wet rubber.", "Try a touch wider off the rubber."],
    "userubber": ["More grip on the dry rubber.", "The rubber's dry, try that line.", "There's grip on the rubbered line."],
}
DIALOGUE.update(FLAGS)
DIALOGUE.update(IMPACT)
DIALOGUE.update(EXCHANGES)
DIALOGUE.update(COACHING)
DIALOGUE.update(TECHNIQUE)
DIALOGUE.update(WEATHER)
DIALOGUE.update(FORECAST)
DIALOGUE.update(LESSONS)
DIALOGUE.update(DIAGNOSTICS)
DIALOGUE.update(SERVICE)
DIALOGUE.update(COOLING)
DIALOGUE.update(RUBBER)
for key, takes in DIALOGUE.items():
    if len(set(takes)) < 3:
        raise ValueError(f"{key} needs at least three distinct takes")
    for take, line in enumerate(takes):
        LINES[key if take == 0 else f"{key}_{take + 1}"] = line

# Render urgent calls with more separation and consonant emphasis. These
# use a separate model session to keep the cadence of the numbers stable.
CALLS = ["gained", "lost", "go", "box", "red", "black", "puncture", "double",
         "finish", "seconds", "okay"]


def load_voice(bank, download, *, seed=77):
    model, weights_hash, config_hash = MODELS[bank]
    folder = model.replace("-", "/")
    for extension, digest in [(".onnx", weights_hash), (".onnx.json", config_hash)]:
        path = CACHE / (model + extension)
        if download and not path.exists():
            path.parent.mkdir(parents=True, exist_ok=True)
            url = f"https://huggingface.co/rhasspy/piper-voices/resolve/{REVISION}/en/{folder}/{path.name}"
            subprocess.run(["curl", "-fsSL", url, "-o", str(path)], check=True)
        if not path.exists() or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            raise RuntimeError(f"Missing or incorrect model file {path}")
    ort.set_seed(seed)
    options = ort.SessionOptions()
    options.intra_op_num_threads = 3
    voice = PiperVoice(session=ort.InferenceSession(str(CACHE / (model + ".onnx")), options,
                                                   providers=["CPUExecutionProvider"]),
                       config=PiperConfig.from_dict(json.loads((CACHE / (model + ".onnx.json")).read_text(encoding="utf-8"))))
    if bank in SPEAKERS:
        # A stock British VCTK speaker, independent of the four original voices.
        voice.tracklab_speaker = voice.config.speaker_id_map[SPEAKERS[bank]]
    return voice


def prepare(data, rate, key):
    """Keep initial consonants and breath tails, level the voice, and avoid splice clicks."""
    data = resample_poly(data, RATE, rate)
    # Measure 5 ms blocks, leaving 20 ms of original audio around detected speech.
    block = RATE // 200
    frames = np.pad(data, (0, -len(data) % block)).reshape(-1, block)
    rms = np.sqrt(np.mean(frames**2, axis=1))
    active = np.flatnonzero(rms > 0.003)
    if not len(active):
        raise ValueError("Silent phrase")
    if key.isdigit() or key in ("seconds", "point", "minus"):
        # A long pause inside a single word precedes an unwanted breath.
        gaps = np.flatnonzero(np.diff(active) > 40)
        if len(gaps):
            active = active[:gaps[0]+1]
    start = max(0, (active[0] - 4) * block)
    audio = data[start:(active[-1] + 5) * block].copy()
    audio *= min(0.9 / np.max(np.abs(audio)), 0.125 / np.sqrt(np.mean(audio**2)))
    ramp = np.linspace(0, 1, RATE // 250)
    audio[:len(ramp)] *= ramp
    audio[-len(ramp):] *= ramp[::-1]
    return np.pad(audio, RATE * 40 // 1000)


def render(voice, key, text, *, length_scale=None):
    short = key.isdigit() or key in ("point", "minus")
    call = key in CALLS
    config = SynthesisConfig(length_scale=0.93 if call else (0.83 if short else 0.92),
                             noise_scale=0.55 if call else 0.45, noise_w_scale=0.32)
    if hasattr(voice, "tracklab_speaker"):
        config.speaker_id = voice.tracklab_speaker
        config.length_scale = 0.82 if short else 0.86
    if length_scale is not None:
        config.length_scale = length_scale
    parts = []
    for phones in voice.phonemize(text):
        # This VCTK model was trained with single tokens for diphthongs.
        # Piper 1.4 emits them as separate characters ("dry", "rain", "tyre").
        if hasattr(voice, "tracklab_speaker"):
            merged = []
            for phone in phones:
                if merged and merged[-1] + phone in voice.config.phoneme_id_map:
                    merged[-1] += phone
                else:
                    merged.append(phone)
            phones = merged
        if call:
            phones = [" "] + phones + [" "]
        ids = voice.phonemes_to_ids(phones)
        data = voice.phoneme_ids_to_audio(ids, config)
        data = data / np.max(np.abs(data))
        parts.append(prepare(data, voice.config.sample_rate, key))
    audio = np.concatenate(parts)
    if not np.isfinite(audio).all() or not RATE * 0.18 < len(audio) < RATE * 5:
        raise ValueError(f"Check synthesis of {key} ({len(audio) / RATE:.2f} s)")
    return np.rint(audio * 32767).astype("<i2").tobytes()


def render_lessons(bank, download):
    voice = load_voice(bank, download)
    clips = {key: render(voice, key, text) for key, text in LINES.items()
             if key.split("_")[0] in LESSONS}
    if bank == "Engineer":
        # The default John take inserts a grunt before "You've found some time".
        # Render the replacement after the full bank to preserve the random
        # sequence for every subsequent cue.
        key = "linegain_3"
        clips[key] = render(load_voice(bank, download, seed=79), key, LINES[key])
    return clips


def generate(bank, download):
    voice = load_voice(bank, download)
    calls = {key: render(voice, key, LINES[key]) for key in CALLS}
    voice = load_voice(bank, download)
    clips = {}
    for key, text in LINES.items():
        if any(key.split("_")[0] in group for group in (EXCHANGES, COACHING, IMPACT, FLAGS, TECHNIQUE, WEATHER, FORECAST, LESSONS, DIAGNOSTICS, SERVICE, COOLING, RUBBER)):
            continue
        if bank == "EngineerF":
            # The isolated digits need a longer vowel in this voice.
            text = {"5": "[[fˈɑːɪv]].", "9": "[[nˈɑːɪn]]."}.get(key, text)
        clips[key] = calls[key] if key in calls else render(voice, key, text)
    if bank == "EngineerK":
        # A hard stop after these isolated numbers produces a drawn-out
        # fricative. Render them with mid-sentence intonation in a separate
        # session so their timing cannot disturb any other take.
        voice = load_voice(bank, download)
        for key in ("15", "50", "52", "58"):
            clips[key] = render(voice, key, LINES[key].replace(".", ","))
    if bank == "EngineerGPF":
        # A fresh session keeps every other take reproducible. Separate
        # the pit status from the command without changing her pitch.
        voice = load_voice(bank, download)
        for key in ("go", "go_2", "go_3"):
            text = "Pit lane open. Go!" if key == "go" else LINES[key]
            clips[key] = render(voice, key, text, length_scale=1.13 if key == "go_2" else 1.06)
    # Split on a cue boundary near the midpoint for compact, separately
    # importable audio files. All offsets are local to the paired WAV.
    banks = ["", "Extra", "More"] if bank in SPEAKERS else ["", "Extra"]
    total = sum(map(len, clips.values()))
    groups = [{} for _ in banks]
    cursor = 0
    for key, pcm in clips.items():
        groups[cursor * len(groups) // total][key] = pcm
        cursor += len(pcm)
    for suffix, group in zip(banks, groups):
        write_bank(bank + suffix, group)


def write_bank(bank, clips):
    stream = io.BytesIO()
    offsets = {}
    with wave.open(stream, "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        for key, pcm in clips.items():
            offsets[key] = [wav.tell(), len(pcm) // 2]
            wav.writeframesraw(pcm)
        duration = wav.tell() / RATE
    payload = stream.getvalue()
    if len(payload) > 8_000_000:
        raise ValueError(f"{bank} exceeds the 8 MB packaging budget")
    OUTPUT.mkdir(parents=True, exist_ok=True)
    (OUTPUT / (bank + ".wav")).write_bytes(payload)
    (OUTPUT / (bank + ".json")).write_text(json.dumps(offsets, indent=2) + "\n", encoding="utf-8")
    print(f"{bank}  {len(offsets)} clips, {duration:.2f} s, {len(payload)} bytes", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rubber-only", action="store_true")
    parser.add_argument("--cooling-only", action="store_true")
    parser.add_argument("--service-only", action="store_true")
    parser.add_argument("--diagnostics-only", action="store_true")
    parser.add_argument("--lessons-only", action="store_true")
    parser.add_argument("--weather-only", action="store_true")
    parser.add_argument("--forecast-only", action="store_true")
    parser.add_argument("--technique-only", action="store_true")
    parser.add_argument("--coaching-only", action="store_true")
    parser.add_argument("--impact-only", action="store_true")
    parser.add_argument("--flags-only", action="store_true")
    parser.add_argument("--voice", action="append", choices=MODELS, help="Render one speaker (repeat to select several)")
    parser.add_argument("--exchanges-only", action="store_true")
    parser.add_argument("--download", action="store_true", help="Download missing voice models")
    args = parser.parse_args()
    for name in args.voice or MODELS:
        if args.rubber_only or not any(value for key, value in vars(args).items() if key.endswith("_only")):
            voice = load_voice(name, args.download)
            write_bank(name + "Rubber", {key: render(voice, key, text) for key, text in LINES.items()
                                         if key.split("_")[0] in RUBBER})
        if args.rubber_only:
            continue
        if args.cooling_only or not any((args.service_only, args.diagnostics_only, args.lessons_only,
                                        args.forecast_only, args.weather_only, args.technique_only,
                                        args.flags_only, args.impact_only, args.coaching_only, args.exchanges_only)):
            # John inserts long pauses at commas. Short sentences keep the
            # warning and instruction together without changing the words.
            pace = {"Engineer": 0.86, "EngineerB": 0.78, "EngineerK": 0.80}.get(name)
            voice = load_voice(name, args.download)
            write_bank(name + "Cooling", {
                key: render(voice, key, text.replace(",", ".") if name == "Engineer" else text, length_scale=pace)
                for key, text in LINES.items() if key.split("_")[0] in COOLING
            })
        if args.cooling_only:
            continue
        if args.service_only or not any((args.diagnostics_only, args.lessons_only, args.forecast_only, args.weather_only,
                                        args.technique_only, args.flags_only, args.impact_only,
                                        args.coaching_only, args.exchanges_only)):
            voice = load_voice(name, args.download)
            write_bank(name + "Service", {key: render(voice, key, text) for key, text in LINES.items()
                                          if key.split("_")[0] in SERVICE})
        if args.service_only:
            continue
        if args.diagnostics_only or not any((args.lessons_only, args.forecast_only, args.weather_only,
                                            args.technique_only, args.flags_only, args.impact_only,
                                            args.coaching_only, args.exchanges_only)):
            voice = load_voice(name, args.download)
            write_bank(name + "Diagnostics", {key: render(voice, key, text) for key, text in LINES.items()
                                              if key.split("_")[0] in DIAGNOSTICS})
        if args.diagnostics_only:
            continue
        if args.lessons_only or not any((args.forecast_only, args.weather_only, args.technique_only,
                                        args.flags_only, args.impact_only, args.coaching_only, args.exchanges_only)):
            write_bank(name + "Lessons", render_lessons(name, args.download))
        if args.lessons_only:
            continue
        if args.forecast_only or not any((args.weather_only, args.technique_only, args.flags_only, args.impact_only,
                                          args.coaching_only, args.exchanges_only)):
            voice = load_voice(name, args.download)
            write_bank(name + "Forecast", {key: render(voice, key, text) for key, text in LINES.items()
                                           if key.split("_")[0] in FORECAST})
        if args.forecast_only:
            continue
        if args.weather_only or not any((args.technique_only, args.flags_only, args.impact_only,
                                         args.coaching_only, args.exchanges_only)):
            voice = load_voice(name, args.download)
            write_bank(name + "Weather", {key: render(voice, key, text) for key, text in LINES.items()
                                          if key.split("_")[0] in WEATHER})
        if args.weather_only:
            continue
        if args.technique_only or not (args.flags_only or args.impact_only or args.coaching_only or args.exchanges_only):
            voice = load_voice(name, args.download)
            write_bank(name + "Technique", {key: render(voice, key, text) for key, text in LINES.items()
                                           if key.split("_")[0] in TECHNIQUE})
        if args.technique_only:
            continue
        if args.flags_only or not (args.impact_only or args.coaching_only or args.exchanges_only):
            voice = load_voice(name, args.download)
            write_bank(name + "Flags", {key: render(voice, key, text) for key, text in LINES.items()
                                        if key.split("_")[0] in FLAGS})
        if args.flags_only:
            continue
        if args.impact_only or not (args.coaching_only or args.exchanges_only):
            voice = load_voice(name, args.download)
            write_bank(name + "Impact", {key: render(voice, key, text) for key, text in LINES.items()
                                         if key.split("_")[0] in IMPACT})
        if args.impact_only:
            continue
        if not args.exchanges_only and not args.coaching_only:
            generate(name, args.download)
        if not args.coaching_only:
            voice = load_voice(name, args.download)
            write_bank(name + "Pit", {key: render(voice, key, text) for key, text in LINES.items()
                                  if key.split("_")[0] in EXCHANGES})
        # Reset the seed for reproducibility in both full and coach-only builds.
        voice = load_voice(name, args.download)
        write_bank(name + "Coach", {key: render(voice, key, text) for key, text in LINES.items()
                                    if key.split("_")[0] in COACHING})
    (OUTPUT / "Dialogue.json").write_text(json.dumps(DIALOGUE, indent=2) + "\n", encoding="utf-8")
