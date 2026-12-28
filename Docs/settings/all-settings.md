# Every Setting

**Key** is what [BS Player Physics](player-physics.md), [zones](zones.md) and [signed changes](signed-changes.md) call it. **In play** says whether they can change it; the rest are set on altvr.app only.

## Abilities

| Setting | Key | Default | In play | What it does |
|---|---|---|---|---|
| Teleport | `enable_teleport` | on | yes | Players can teleport themselves. |
| Teleport range | `teleport_max_range` | 0 | yes | The furthest they can teleport, in metres (0 to 100). 0 leaves it to each player's own setting. It only ever shortens a player's range. |
| Teleport speed | `teleport_speed` | 0 | no | Above 0, every player's teleport carries them to where it lands at this speed, in metres per second (1 to 100), whatever their own Smooth Teleport setting. 0 leaves it to each player. |
| Time between teleports | `teleport_cooldown` | 0 | no | The fewest seconds (0 to 60) a player must wait after teleporting before they can teleport again. Teleports made by your scripts don't wait. |
| Run | `enable_run` | on | yes | Off keeps everyone at walking speed. |
| Jump | `enable_jump` | on | yes | |
| Crouch | `enable_crouch` | on | yes | |
| Grab | `enable_grab` | on | yes | Pick objects up by hand. |
| Distance grab | `enable_force_grab` | on | yes | Grab objects from a distance. |
| Grapple | `enable_spider_man` | off | yes | Swing from surfaces with a rope. |
| Wing flight | `enable_bird_flight` | on | yes | Players who have wings can fly with them. |

## Player physics

| Setting | Key | Default | In play | What it does |
|---|---|---|---|---|
| Gravity | `physics_gravity` | 9.8 | yes | Metres per second squared, -100 to 100, for players and objects. 0 is weightless; a negative number pulls upwards. |
| Walking speed | `physics_move_speed` | 3.25 | yes | Metres per second. Running is 1.4 times this. |
| Walking acceleration | `physics_move_acceleration` | 4.6 | yes | How quickly players reach walking speed. At least 2.2. |
| Air control speed | `physics_air_control_speed` | 2.4 | yes | The speed players can steer at in the air. |
| Air control acceleration | `physics_air_control_acceleration` | 6 | yes | How quickly they steer in the air. |
| Drag | `physics_drag` | 0 | yes | Slows the player's body down. |
| Free fall spin drag | `physics_free_fall_angular_drag` | 6 | no | How quickly a tumbling player's spin slows. Only players who turned on Free Fall in their own settings tumble. |
| Jump strength | `physics_jump_strength` | 1 | yes | 2 is twice as strong. |
| Hand strength | `physics_hand_position_strength` | 1 | yes | How strongly hands follow the controllers. |
| Hand turning strength | `physics_hand_rotation_strength` | 1 | yes | The same for their rotation. |
| Hand springiness | `physics_hand_springiness` | 10 | yes | At least 0.01. |
| Grapple range | `physics_grapple_range` | 512 | yes | Metres. |
| Grapple reel speed | `physics_grapple_reel_speed` | 1 | yes | |
| Grapple springiness | `physics_grapple_springiness` | 10 | yes | At least 0.01. It applies from the next rope fired. |
| Gorilla movement | `physics_gorilla_mode` | off | yes | VR only: move by pushing off surfaces with the hands. |

Numbers go from 0 to 10,000 unless it says otherwise (the grapple's range to 1,000,000).

## Scripts

| Setting | Key | Default | In play | What it does |
|---|---|---|---|---|
| Scripts may change physics | `script_physics` | `any` | no | `off`, `signed` or `any`. See [World Settings](overview.md#scripts-may-change-physics). |
| Scripts may move players | `allow_script_teleport` | on | no | Scripts can teleport players. |
| Anyone may use developer tools | `enable_dev_tools` | off | no | Everyone in the world can open its page's developer tools and run their own code in it. Off, only the world's owner, its moderators and SideQuest staff can. Only the owner can change it. |

## Players, voice, safety net, display and network

Set on altvr.app only.

| Setting | Key | Default |
|---|---|---|
| Name tags, avatars, pointing at players, hold hands, radar | `enable_nametags`, `enable_avatars`, `enable_user_ui_collider`, `enable_hand_hold`, `enable_radar` | on |
| Browser streaming | `enable_browser_streaming` | on |
| Portals: players can open portals to other worlds from their menu, and see ones other players open. Your world's own BS Portals always work | `enable_portals` | on |
| Gesture Effects: players' hand gestures (clap, heart, finger gun, the Altspace logo, fireworks, blown kiss) play effects everyone sees. Off, none play here | `enable_gesture_effects` | on |
| Custom avatars: players' own uploaded avatars show here, for players who leave their Custom Avatars setting World Controlled. Off, they wear their usual look | `allow_custom_avatars` | on |
| Custom avatar scripts: custom avatars run their scripts here. Each player still chooses how much of other players' avatars runs for them, and Full Trust runs them even where this is off | `allow_custom_avatar_scripting` | off |
| Player size: how big players are here. 0.5 is half their normal size, 2 is double. With **Scripts may change physics** at Never or Signed, nothing in the world changes it | `player_scale` | 1 (0.25 to 4) |
| Voice distance | `voice_distance_multiplier` | 1 (0.1 to 10) |
| Megaphone | `megaphone` | `volumes` (`moderators`, `volumes` or `everyone`) |
| Megaphone distance | `megaphone_distance_multiplier` | 0, which follows the voice distance (or 0.1 to 100) |
| Safety net, its height | `enable_safety_net`, `safety_net_height` | on, -250 m |
| Distance limit | `enable_distance_limit` | on |
| Refresh rate | `refresh_rate` | 72 (60 to 144) |
| Clipping planes | `clipping_near`, `clipping_far` | 0.02, 1500 |
| Avatar updates | `avatar_sync_mode` | `social` (`social` or `action`) |

Who can join, capacity, private instances, object spawning and cloning are on the same tab and are not settings of the app.
