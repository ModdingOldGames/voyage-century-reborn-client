# Changes to our own item models

## 2026-12-28 (third delivery): 14 outfit repairs, two hats and places of put-away weapons

- Adjusted cloth or footwear for movement on 3490006, 3490010, 3490014, 3490020, 3490021, 3490022, 3490029, 3490033, 3490036, 3490042, 3490043, 3490045, 3490046, 3490114. Joined identical vertices and refreshed the previews.
- Corrected the heel weights on 3490114. Some leg still shows at the front of 3490010 and the back of 3490029.
- Added the Straw Mask (4950030, 4950530) and Silver Miner's Hood (4950033, 4950533). Both require the client's hair-hiding support.
- Adjusted 89 stowed weapon positions for 16 outfits across both movement sets, including company outfits. The model-specific offsets are unchanged.
- Checked in posed views and with ItemModelCheck. Live gameplay remains untested.

## 2026-12-28 (third delivery): repairs to 10 company outfits

- Adjusted cloth or footwear for movement on 3490055, 3490056, 3490063, 3490075, 3490077, 3490079, 3490081, 3490088, 3490090, 3490092. Joined identical vertices and refreshed the previews.
- Corrected shoe weights on 3490055 and 3490056 and kept the cape below the collar on 3490056.
- Retained a step beside the back slit on 3490088, 3490090 and 3490092 to keep the boots covered. The upper arm can still show under the cape on 3490079.
- Matching stowed weapon positions ship with the same day's third ItemModels delivery.
- Checked in posed views and with ItemModelCheck. Live gameplay remains untested.

## 2026-12-28 (second delivery): eight animals, newer movement set, repairs to outfits, hats and weapons

The owner approved the delivery.

- animals/4998195 ox (stands, walks, runs, lies down, gets up) and animals/4998196 bull (fights: thrust and hook, made for a distance of 1.8 m from middle to middle): 2,496 triangles, 39 joints, texture 1024 each; all own work, licence CC-BY-SA-4.0. Sounds are numbers of the game's own sounds. Known: at 1.5 m the bull's horns go into the enemy at the hit; not seen in the running game.
- animals/4998197 water buffalo: 2,494 triangles, 39 joints, texture 1024, eleven clips (also lie, lie_down, get_up), made for a distance of 1.8 m like the bull; strikes with the front curve of the horns. Known: in death the head rests on the lower horn and dips up to 3 cm into the ground.
- animals/4998901 spotted hyena: 2,488 triangles, 31 joints, texture 1024, eight clips, made for a distance of 1.5 m.
- animals/4998902 striped hyena: 2,496 triangles, same skeleton, 0.75 m at the shoulder, eight clips of its own timing, distance 1.5 m. Known: close up the tail hair begins with a hard edge.
- animals/4998904 Barbary ape (2,352 triangles, 0.62 m) and animals/4998905 baboon (2,496 triangles, 0.77 m), one skeleton of 34 joints, texture 512 each, nine clips (stand, stand_1, stand_2 sitting, walk, run, attack, attack_2, wound, death), made for a distance of 1.5 m. Known: in the baboon's death the hands hang in the air for a moment; one hand of the dead ape ends about 9 cm above the ground.
- animals/4998903 long-tailed macaque: 2,438 triangles, 38 joints, texture 512, 0.57 m standing; four clips: stand, stand_1 (sits), stand_2 (sits, looks into the hand and eats), walk; no attack and no death, only to look at. Known: the hand is empty.
- animations/sheathing: wear_push_pose, wear_left_push_pose, wear_newaxes_push_pose and wear_sidepistol_push_pose now also hold the outfits 3490111 to 3490122 (measured on the staged meshes of the Lava Coat and the Fleece, so deliver them together); the values of the 110 earlier outfits are unchanged. Known: on women walking the shaft on the back stands 3 to 5.6 cm off; axes cut up to 5 cm into the swinging tail of long coats for a moment. Only for the default movement set. The values of 16 repaired outfits, 10 of them company outfits, were fitted anew in both sets.
- animations for the newer movement set: sheathing/wear_push_pose.new.json, wear_left_push_pose.new.json, wear_newaxes_push_pose.new.json, wear_sidepistol_push_pose.new.json (all 122 outfits) and dual-wield/offhand_blade and offhand_pistol .man.new.json/.woman.new.json (same clips, lengths and hit times, own keys). A .new.json replaces the common file whole. New for both sets: sheathing/wear_model_push.json and wear_model_push.new.json, small extra values per weapon model (4900050, 4900061; newer set also 4900047, 4900060), added to the outfit's value. Known: a drawn hip blade still comes to 5 cm from the head in the blend with the run of the newer set; capes 3490074, 078, 080 are cut by pistols; the Tiger-Hunter's Gun still cuts up to 7 cm at its worst point in walking.
- 3490017/018 Navy Flag Officer's Coat and 3490019/020 Infantry Flag Officer's Buff Coat: sitting on a chair, a ledge and the floor put right (new skin weights on the skirts; 017/018 have a seat between the legs, 12 triangles more; 019/020 boot cuffs have an outside face, 40 triangles more, so the ragged black ring at the knee is now brown leather, also when standing). Known: seen from the side the back hem hangs to a corner on the chair; a small stiff fold at the belly of 3490018; tails move by about 1 cm on average in walking and running.
- 3490037/038 Carol Robe: the cuffs sit close round the wrists instead of standing off as open rings, the sleeves run into them and the cape follows the arms; the sleeves are therefore a little narrower. Triangles unchanged.
- Small faults put right, triangles unchanged: 3490007 and 3490035 (notch at the back of the wide sleeves), 3490025 (black blots on the breeches, powder charges set against the chest), 3490031/032 (scarf end no longer floats), 3490043 (black blots on the breeches, all colours), 3490049 (sleeve tops under the cape).
- Hats, small faults put right for man and woman, shape and seat unchanged: 4950001/501 (cheek guards bent round the head), 4950006/506 (wings set into the crown), 4950007/507, 4950009/509, 4950010/510, 4950011/511 (open slit between crown and brim; cockade laid on; band colour no longer on top of the crown), 4950008/508 (bead strings hang on the brim), 4950019/519 (cords laid on the crown), 4950503 (gold ball and knot).
- Collars: the ponytail no longer cuts through the back of the collar on 3490002, 003, 004, 009, 024, 026, 028, 029, 039, 049, 050; only the back of the collar was reshaped (about 2 to 7 cm at single points), triangles unchanged. In the same files: 3490003 and 3490004 black blots on the breeches gone in all colours, 3490004 dark painted mark at the back of the collar gone in all colours, 3490026 powder charges against the chest, 3490050 sleeve tops under the cape. Checked with the ponytail, with short hair and without hair. Known: the collar of 3490002 is clearly deeper at the back and shows a few small red spots beside the shoulder flaps; 3490026 a small red nick at the right shoulder in running; 3490028 a very small dark spot at the shoulders in running and sitting.
- Walking and running: the leg no longer comes through the skirt, or clearly less, on 3490013, 017, 019, 025, 027 and 3490105; the hem follows the legs. Known: a narrow wedge of leg still shows at the back of 017, 019 and 025 in walking, a small tip of the greave on 027, on 105 the leg under the raised back hem; standing, seen from the side, the leg just under the hem of 017, 019 and 025 is about 2 cm slimmer.
- Weapons, small gaps between parts closed, nothing else changed: 4900010 and 4900011 (blade into the guard), 4900004 and 4900021 (priming pan to the barrel; 4900021 also muzzle rings), 4900005 and 4900017 (small ornaments, tassel cord), 4900053 (collar under the pommel), 4900064 (grip to the guard). Known: the .blend of 4900017 is older than its .glb.
- 3490109/110 The Stilt-Shepherd's Fleece: the fleece collar is one closed roll at the nape instead of a V with two corners; only the back of the collar changed. 3490110 (woman): new skin weights in front of the skirt, so that the thighs no longer come through when she sits on a chair, a ledge or the floor. The skirt lies on the thighs, bends over the knees and sags between them. Known: on a ledge a small notch over the knees shows skin.
- 3490111/112 The Lava Coat: slit in the back along the centre seam, closed when standing, and the lower tail follows the calf, so that the raised leg no longer comes through the cloth. Known: in long strides the slit opens and shows trousers and dark lining; at the sharply bent knee the hem makes a small point (man) or a flat flap (woman).
- Repaired outfits: equal points joined, so the files are smaller; triangles and look unchanged (corners proved for every file, five compared in the client's capture program, 3490074 looked at in the running game).
- Preview pictures: old ones, some of which showed 0.70 parts, moved out of this folder; new ones (preview/sheet.png, for outfits with dye colours also colours.png) show our own models only.
- Apart from 3490074 nothing of this delivery has been seen in the running game.

## 2026-12-28 (second delivery): repairs to 29 company outfits

The owner approved the delivery.

- 3490055 Supercargo's Coat, man: new skin weights on the coat skirt (527 points), so that it no longer breaks into splinters when he sits on the floor, a chair or a ledge; shape, texture and triangles unchanged; the .blend brought up to date. The pointed corner of the tail that flew out behind in walking and running now hangs with the cloth. Known: climbing down from a ledge the thighs show from above; a narrow slit at the side vent on the chair.
- 3490051 Clerk's Coat and 3490053 Writer's Coat, men: hidden breeches and waistcoat no longer come through the seat of the coat when sitting. Known: a narrow slit at the seat of 3490053 shows a little waistcoat.
- 3490070, 3490072, 3490074 doublets, women: the back slit opens for the kick, so calf and boot no longer come through; the leg under the skirt is up to 2 cm slimmer. In walking and running the back of the coat now goes over the boot. Known: in running a very small dark patch of boot shows on 3490074.
- 3490093 to 3490096 longcoats: see-through slit at the back vent closed; on 3490093, 095 and 097 the breeches no longer come through the right tail in walking. Known: a narrow strip shows in the slit of 3490097. 3490097/098 Fellow's Longcoat: the panel between the tails is lined and shows the green coat cloth outside instead of dark blue.
- 3490067/068: buckle set against the belt. 3490081/082: hair-thin crack under the collar band closed.
- 3490081 to 3490086 and 3490099 to 3490104, Black Pennant plates: when bending far forward (falchion blow and others) one no longer looks through the back between breastplate and hips; a ring of arming-coat cloth closes the waist, the same number of never visible triangles was removed. On 3490099 to 3490104 the hair-thin crack under the collar band is closed as well. Known: a thin red strip can show at the waist of 3490101 in running (3490103 has the same shape), on 3490099 only a hairline; when 3490099 sits down, a dark strip of breeches shows below the red cloth.
- 3490086: the ponytail no longer cuts through the back of the collar.
- Walking and running: on 3490087, 3490089 and 3490091 the breeches no longer come through the back of the robe; on 3490055 the dark patch at the front of the coat is gone. Known: more small gaps by number (not seen as faults) when sitting on the floor (087, 089, 091) and in falling (055).
- Repaired outfits: equal points joined, so the files are smaller; triangles and look unchanged (corners proved for every file, five compared in the client's capture program, 3490074 looked at in the running game).
- Preview pictures: old ones, some of which showed 0.70 parts, moved out of this folder; new ones (preview/sheet.png, for outfits with dye colours also colours.png) show our own models only.
- Apart from 3490074 nothing of this delivery has been seen in the running game.
- game-pieces-sheets (six pictures of 0.70 pieces, only for looking at) moved out of this folder.

## 2026-12-27: the pack animals

Coats with ears and tail for the donkey (4998191) and the mule (4998192), a coat with ears for the pack horse (4998193), and 24 packs (4998111 to 4998234) for donkey, mule and horse: saddle, side packs and top roll in four grades. Original work, CC-BY-SA-4.0. The parts hang on bones of the 0.70 animals; nothing of 0.70 is in the files.

## 2026-12-27: the main-gauche and its sheath

The first blade for the off hand. Original work, CC-BY-SA-4.0; design after a concept picture generated for the project.

- 4900039 Main-Gauche, 1,096 triangles, and 4900045, its sheath, 582 triangles. One 512 x 512 texture each.
- `beltTurn` in the .json of 4900039: at the belt blade and sheath are turned 75 degrees about their length, so that the shell lies on the cloth.

## 2026-12-27: the company ships

15 new hulls, five grades for each company. Original work, CC-BY-SA-4.0, "OpenVCO original item models".

- East India Company: 2019021 Company Ketch, 2019022 Factory Brig, 2019023 Fleet Merchantman, 2019024 Company Armed Trader, 2019025 Great East Indiaman.
- Astrolabe Society: 2019031 Society Cutter, 2019032 Topsail Schooner, 2019033 Survey Bark, 2019034 Expedition Ship, 2019035 Society Flagship.
- Black Pennant: 2019041 corvette, 2019042 brig, 2019043 frigate, 2019044 cruiser, 2019045 flagship.

Each has four hull colours, a simple mesh for the distance, the company's figurehead and flag labels of its own.
Gaff sails are part of the model on 2019021, 2019022, 2019023, 2019031, 2019032, 2019033 and 2019042; they do not billow.
