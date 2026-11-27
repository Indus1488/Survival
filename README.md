# Survival

3D single-player first-person survival game built in Unity with C#. The project is being developed as a grounded, realistic survival experience inspired by games such as Rust. The current scene is a temporary gameplay blockout; placeholder geometry will later be replaced with free, properly licensed 3D assets.

> **Current project status:** Stage 1 — playable prototype foundation. Resource gathering and a basic inventory are working. Crafting and the code-driven environment foundation are the next planned systems.

## Project principles

- First-person camera attached to the player root.
- C# gameplay systems, using Unity Input System where applicable.
- Keep systems modular: movement, inventory, gathering, interaction, crafting, environment, damage and weapons should not become one large script.
- Preserve working systems when adding new features.
- Prefer free assets. Do not build final houses, trees, rocks or other environment models out of placeholder primitives.
- Keep future multiplayer in mind through clear separation of player state and world systems, but do not add networking until the single-player foundation is stable.
- The current procedural/blockout location is temporary and is not the final art direction.

## Development roadmap

Status key: [x] completed / working, [~] in progress or partially implemented, [ ] not started.

### Stage 0 — Empty project and technical foundation

- [x] Create the Unity project.
- [x] Initialize the Git repository and connect it to GitHub.
- [x] Add a Unity .gitignore so generated folders such as Library, Temp, Obj and Builds are not committed.
- [x] Establish the C# + Unity Input System workflow.
- [x] Create the GitHub repository: https://github.com/Indus1488/Survival

### Stage 1 — Core playable prototype

Goal: a player can enter the test scene, move around, and interact with basic world resources.

#### 1.1 Player and first-person controls
- [x] Player root with CharacterController.
- [x] First-person camera attached to the player.
- [x] WASD movement.
- [x] Mouse look.
- [x] Sprint, crouch and jump.
- [~] Character model and animation integration; current animation setup is temporary and needs improvement.
- [ ] Final first-person arms/body visibility and camera clipping polish.

#### 1.2 Temporary test location
- [x] Procedural blockout/test location generator.
- [x] Basic placeholder geometry for testing.
- [x] Initial directional light and fog setup.
- [ ] Replace the blockout with a designed world after the gameplay foundation and asset selection are ready. Current primitive buildings/objects are not final assets.

#### 1.3 Resource gathering
- [x] Resource nodes for test resources such as trees and rocks.
- [x] Hit resources with the left mouse button.
- [x] Hit reaction: resources shake when struck.
- [x] Resource depletion and removal when exhausted.
- [x] Add gathered resources to the existing inventory.
- [x] Keep gathering logic separate from inventory data/UI.

#### 1.4 Basic inventory
- [x] Inventory system exists.
- [x] Tab opens/closes the inventory UI.
- [x] Display item names and stack quantities as a simple list.
- [~] Current UI is functional but temporary: no final icons, grid slots, drag-and-drop or hotbar yet.
- [ ] Later: visual grid/slots, item icons, drag-and-drop, stack splitting and quick-access hotbar.

#### 1.5 World interaction
- [x] Interactable component/framework exists for objects intended to use the E key.
- [~] Needs an in-scene test with actual doors/containers.
- [ ] Add and test usable doors, containers and other world objects when suitable assets/test objects are ready.

### Stage 2 — Core survival gameplay systems

Goal: establish the main gameplay loop before building out the final world.

#### 2.1 Crafting system — next gameplay system
- [ ] Inspect and integrate with the existing Inventory and ItemData.
- [ ] Recipe data that can be extended without rewriting crafting logic.
- [ ] Crafting window and recipe list.
- [ ] Show required materials and quantities.
- [ ] Check available resources before crafting.
- [ ] Remove ingredients and add the crafted item to the existing inventory.
- [ ] Handle insufficient materials and inventory capacity.
- [ ] Add initial test recipes for improvised survival tools/weapons (for example a wooden spear, sharpened stick, stone axe and stone pickaxe; exact recipes/balance to be decided).
- [ ] Test that gathering and inventory still work after integration.

#### 2.2 Item and equipment foundation
- [ ] Define how world items, inventory items and equipped items relate.
- [ ] Equip/unequip items without duplicating inventory systems.
- [ ] Prepare tool/weapon data for later melee and firearm systems.

#### 2.3 Player survival stats
- [ ] Health and damage foundation.
- [ ] Hunger and thirst.
- [ ] Status feedback in HUD.
- [ ] Death and respawn rules.
- [ ] Keep these systems independent and extensible.

#### 2.4 Interaction and world objects
- [ ] Complete E-key interaction testing.
- [ ] Containers and loot storage.
- [ ] Doors and other usable objects.
- [ ] Consistent interaction prompts and feedback.

### Stage 3 — Environment and atmosphere (code-first foundation)

Goal: improve how the world looks and feels using systems that can be implemented in code now, without depending on final 3D assets.

#### 3.1 Environment/lighting controller — current environment task
- [ ] Inspect the actual render pipeline (Built-in/URP/HDRP), project settings and current scene before implementation.
- [ ] Create a configurable environment controller rather than scattering lighting settings across unrelated scripts.
- [ ] Improve directional sunlight, ambient/environment lighting, shadow settings and color balance.
- [ ] Add a configurable time-of-day cycle with gradual sun/light rotation and smooth lighting transitions.
- [ ] Add configurable fog/atmospheric distance and smooth transitions.
- [ ] Use compatible skybox/ambient settings where possible; do not assume a particular render pipeline or shader.
- [ ] Expose practical settings in the Inspector and provide safe defaults.
- [ ] Ensure the system can be reused when the temporary map is replaced.

#### 3.2 Basic weather framework
- [ ] Add configurable weather states such as clear, overcast, fog and rain.
- [ ] Implement code-generated rain particles if compatible with the project's render pipeline.
- [ ] Smoothly blend weather-related fog and lighting values.
- [ ] Keep weather separate from the time-of-day logic, with a clear way for the two systems to cooperate.
- [ ] Do not create final cloud, tree, house or landscape models in code.

#### 3.3 Environmental sound
- [ ] Add optional ambient audio sources and configurable AudioClip slots.
- [ ] Support wind, rain and location ambience when free audio assets are selected and assigned.
- [ ] Do not invent or generate placeholder audio files as if they were final assets.

#### 3.4 Foliage wind
- [ ] Later, investigate a reusable wind parameter/system for compatible foliage shaders/materials.
- [ ] Implement visible foliage movement only after suitable foliage assets/shaders are imported.
- [ ] Do not deform placeholder buildings or create replacement trees procedurally.

### Stage 4 — World art and location production (asset-driven)

Goal: replace the temporary blockout with a coherent, realistic survival environment.

- [ ] Select and import free, properly licensed environment asset packs.
- [ ] Replace placeholder houses/buildings with quality 3D building assets.
- [ ] Replace placeholder trees, bushes, rocks and ground materials with suitable assets.
- [ ] Create a coherent landscape and terrain.
- [ ] Set up colliders, navigation/occlusion as appropriate, LODs and performance settings.
- [ ] Create points of interest and believable abandoned locations.
- [ ] Revisit lighting, fog, weather and ambient audio with the final assets in place.

### Stage 5 — Combat and threats

- [ ] Basic melee combat using improvised tools/weapons.
- [ ] Weapon handling and hit detection.
- [ ] Firearms: pistols, shotguns and rifles.
- [ ] Reloading, ammunition and weapon state.
- [ ] Damage feedback and balancing.
- [ ] Enemy AI: perception, investigation, pursuit, attack and losing the target.
- [ ] Do not build a full enemy system until the player damage/combat foundation is ready.

### Stage 6 — Gameplay content and progression

- [ ] Loot distribution and resource balance.
- [ ] More craftable items and equipment.
- [ ] More locations, points of interest and environmental storytelling.
- [ ] Survival progression and difficulty tuning.
- [ ] Save/load system.
- [ ] Tutorial/onboarding and settings.

### Stage 7 — Optimization, testing and future multiplayer preparation

- [ ] Profile CPU, GPU, memory and scene loading.
- [ ] Optimize environment assets, lighting, physics and scripts.
- [ ] Test complete gameplay loops and edge cases.
- [ ] Separate authoritative gameplay state from presentation/input where needed.
- [ ] Evaluate networking architecture only after core single-player systems are stable.
- [ ] Multiplayer is a future goal, not a feature currently implemented or guaranteed to be a one-day conversion.

## Current task queue

1. **Crafting system** — planned as the second Claude task. Must integrate with the existing inventory; do not create a duplicate inventory or ItemData system.
2. **Environment/atmosphere code foundation** — the third Claude task: focus on code-driven lighting, time of day, fog and a reusable weather foundation. Do not build or replace environment models.
3. Return to the roadmap and update this README after each completed milestone. Mark an item complete only after it has been implemented and tested in Unity.

## Important implementation rules for AI coding assistants

1. Inspect the current repository and relevant scripts before changing anything.
2. Do not assume a file, component, input action, render pipeline or asset exists. Verify it first.
3. Do not create duplicate Inventory, ItemData, HUD, player movement or gathering systems.
4. Do not rewrite working systems just to make a new feature easier.
5. Keep changes scoped to the requested task. Explain any required changes to existing scripts before making them.
6. Prefer separate, focused scripts and reusable data/configuration over one giant manager.
7. Do not add paid assets, packages or services. Ask before adding external dependencies.
8. Provide exact Unity setup instructions: which GameObject to select, which component to add, and which Inspector fields to assign.
9. After implementation, report changed/created files, setup steps, tests performed and known limitations.
10. Update this README when a milestone is genuinely complete; do not mark untested work as complete.

## Current known implementation

- Player movement script: Assets/Scripts/PlayerMovement.cs.
- Gathering scripts are under Assets/Scripts/Gathering/.
- Item/inventory scripts are under Assets/Scripts/Items/.
- Interaction scripts are under Assets/Scripts/Interaction/.
- HUD scripts are under Assets/Scripts/UI/.
- The current map generator is under Assets/Scripts/Editor/BasicLocationGenerator.cs.
- Exact contents and responsibilities should always be verified in the repository before editing.
