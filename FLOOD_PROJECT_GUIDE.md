# Flash Flood — project guide (Unity 6.6)

The fire game was turned into a **flash-flood rescue game**. The old fire version is saved in `C:\Users\youss\Hriga2_fire_backup`.

## 1. The game

An office building is flooding. Water comes in from the river and from exactly two burst plumbing pipes: one visibly emerges from the west wall and one rises from the floor. The water keeps rising up to 3 m.

An open yellow **Emergency Sandbag Case** sits in the southeast corner and holds five individually grabbable sandbags. A bag seals a pipe on contact; sealing even one source makes the overall water level recede.

**High ground** = the two mezzanines (stairs at the north wall). The west stairs get blocked by debris after the surge, so everybody must use the east ones.

### How people save themselves
| Who | How |
|---|---|
| **Evacuees** (NavMesh agents) | Wander while waiting. Run to the nearest *reachable* high ground when the alarm sounds, when the water reaches their knees, or when they **see** a burst plumbing pipe (VisionSensor). Wading/swimming slows them down. People who cannot swim **freeze** when the surge hits ("HELP!") and drown after 12 s in deep water unless rescued. |
| **The player** | Climb the stairs to the high ground, **swim** (Space = up, Ctrl = dive), watch the **oxygen** bar, put on a **lifebuoy** (F) to float and not drown, jump onto/behind **floating furniture** (chairs, yoga balls... have buoyancy). |
| **The player rescuing others** | Pull the **alarm** (E), take **lifebuoys** (E) and **throw** them (RMB, with aim assist) at frozen people; take a sandbag from the emergency case with **E** (or grab one with an XR hand/controller), then place or throw it onto a burst pipe to seal it and make the water recede. |

Win: everybody (and you) on the high ground. Lose: someone drowns, you drown, or the 2:30 timer ends.

## 2. Tutor checklist → where it is in the project

| Requirement | Where |
|---|---|
| Physics (Rigidbody, forces) | `PlayerController` (`AddForce` in `FixedUpdate`, Impulse jump, VelocityChange moves), `Buoyant` (Archimedes force on furniture), `JetZone` (water jet pushes bodies), `Lifebuoy` / `Sandbag` projectiles, `PM_NoFriction` physic material, Continuous collision detection |
| Collisions / triggers | `Sandbag`, `Lifebuoy` (`OnCollisionEnter`), `RefugeZone`, `JetZone` (`OnTriggerEnter/Stay/Exit`, `CompareTag`) |
| Geometric transformations | `FloodManager` (water volume scaled/moved), `FloodLeak` (scale pulse), `SurgeBlock` (falling debris), `LifebuoyPickup` (rotation), `RefugeSign` (bobbing), `Billboard`, `AlarmBeacon` |
| Find / manipulate GameObjects | `FindAnyObjectByType`, `FindObjectsByType`, `GameObject.Find("SpawnPoints")`, `GetComponentInParent`, tags, `SetActive` |
| Instantiate / Destroy | sandbags & lifebuoys thrown, evacuees spawned (`EvacueeSpawner`), pick-ups and plugged leaks destroyed; the two plumbing bursts are fixed and do not spread |
| User input | **new Input System** — `Assets/FloodControls.inputactions` (Move, Look, Jump, Fire, Interact...). `PlayerController` subscribes to `performed` callbacks in `OnEnable` and unsubscribes in `OnDisable`; works with keyboard + mouse **and gamepad** |
| AI Navigation | `NavMeshSurface` (baked), `NavMeshAgent` evacuees (`Evacuee`: pathfinding, `CalculatePath`, `SamplePosition`, wander, flee to refuge, speed by water depth, avoidance priority), `NavMeshObstacle` with carving (`SurgeDebris`), perception (`VisionSensor`: distance → angle → raycast, scan interval, gizmos) |
| User interfaces | UI Toolkit: `MainMenu.uxml/.uss` + `MenuController` (Play / Options / Quit, Slider, Toggle, DropdownField, Foldout), `HUD.uxml/.uss` + `HUDController` (classes, `Q<>` in `OnEnable`, callbacks removed in `OnDisable`, **data binding** with `[CreateProperty]`, `ListView` mission log, Scale With Screen Size 1920×1080) |
| Animation | `CharacterSetup` builds an Animator Controller (Blend Tree on `Speed`, Swim / Panic / Drown / Cheer states, `Has Exit Time` off) from any imported humanoid; `CharacterAnim` drives the parameters from code |
| 3D environment | Two-level office built from the Office Essentials pack (desks, chairs, sofas, kitchen, vending machines, windows, lights), mezzanines with railings and stairs, outside flooded street and city silhouette |

## 3. Characters (animated humans, imported)

Four animated **civilians** (no soldiers, no robots) are in `Assets/Characters/Civilians/`: **Male_Casual**, **Male_Suit**, **Female_Casual**, **Female_Dress**. They come from Quaternius' free *Animated Men / Animated Women* packs (CC0 = free for any use, credit appreciated: quaternius.com). They are low-poly FBX files of about 2 MB each (8 MB in total), each with its own embedded animations.

| State | Animation | Where it comes from |
|---|---|---|
| Waiting / walking / running | Blend Tree on the `Speed` parameter: Idle → Walk → Run | clips inside each FBX |
| Swimming | Walk clip + a procedural lean and float at the water surface (`CharacterAnim.LateUpdate`) | the packs have no swim clip, so it is done with code (geometric transformation) |
| Panic ("HELP!") | `HelpWave_<name>.anim`: both arms raised and waving | **generated** by `CharacterSetup.MakeHelpWave` from the Idle clip (the raise axis is found numerically per skeleton) |
| Reaching safety / rescued | `Jump` (cheering) | inside each FBX |
| Drowning | `Death` | inside each FBX |

* The FBX **Loop Time** boxes (Inspector > Animation tab, as in the course) are set by `CharacterSetup.ConfigureModelClips`: on for idle / walk / run, off for death / jump.
* **Tools → Flood → 1 - Build Flood Scene** finds every skinned character under `Assets/`, builds one Animator Controller per character (Has Exit Time off; transitions on `Speed` / `Swimming` / `Panic` / `Drowning` / `Rescued` / `Cheer`) and an `Evacuee_<name>` prefab (NavMeshAgent, capsule collider, kinematic Rigidbody, `Evacuee`, `CharacterAnim`, `VisionSensor`, "HELP!" label), then rebuilds the scene. `EvacueeSpawner` cycles through the prefabs so the crowd mixes the four people.
* To add more people: drop any humanoid FBX with animations anywhere in `Assets/` (same Quaternius packs have more outfits: `Male_Shirt`, `Female_TankTop`...) and run the same menu. Clips are matched by name (idle / walk / run / swim / panic / drown / cheer).

I could not find any tool called "Action Forge": if you meant *Asset Forge* (Kenney), it exports static models, so use it for props/environment, not for animated people. Tell me if you meant something else.

## 4. Run / test

* Open `Assets/Scenes/MainMenu.unity` and press Play (the Build Settings order is MainMenu → Flood_Demo).
* Automated checks: **Window → General → Test Runner → PlayMode → Run All** (water rising, sandbags sealing a leak, swimming + oxygen + lifebuoy, full rescue to victory, defeat, input actions, HUD binding, menu buttons).
* Batch run (no editor window): `Unity.exe -batchmode -nographics -projectPath <project> -runTests -testPlatform PlayMode -testResults results.xml`. Last result: **9 / 9 passed** (5 runs in a row). The 10th test, `G_Screenshots`, only runs when the environment variable `FLOOD_SHOT_DIR` is set (it renders 12 views of the level to PNG) and needs graphics, so run it **without** `-nographics`.
* Asset-store materials made for the built-in pipeline render **magenta** in URP. The builder now converts every Standard-shader material under `Assets/nappin` to URP/Lit automatically (`FloodEditorUtil.UpgradeMaterialsToUrp`); do the same for any pack you add (or use Edit > Rendering > Materials > Convert Selected Built-in Materials to URP).
* Tuning numbers (rise speed, drown time, evacuee speed...) are public fields on `FloodManager`, `GameManager`, `Evacuee`, `PlayerController`.
