#!/usr/bin/env python3
"""Create and verify explicitly identified Windows technical previews.

This stdlib-only check never starts or extracts a player. Checksums establish
integrity against a trusted receipt and source commit; they are not signatures.
No Godot save, Unity activation file, or raw build log belongs in a download.
"""

from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import stat
import struct
import sys
import unicodedata
import zipfile
import zlib


EDITOR_VERSION = "6000.3.26f1"
EDITOR_REVISION = "de8167e7440c"
PREVIEW_VERSION = "0.1.0-phase3"  # Historical downloads remain verifiable.
PREVIEW_VERSIONS = {3: PREVIEW_VERSION, 6: "0.2.0-phase6", 7: "0.3.0-phase7",
                    8: "0.4.0-phase8", 9: "0.5.0-phase9", 10: "0.6.0-phase10", 11: "0.7.0-phase11",
                    12: "0.8.0-phase12", 13: "0.9.0-phase13", 14: "0.10.0-phase14", 15: "0.11.0-phase15",
                    16: "0.12.0-phase16", 17: "0.13.0-phase17", 18: "0.14.0-phase18", 19: "0.15.0-phase19", 20: "0.16.0-phase20",
                    21: "0.17.0-phase21", 22: "0.18.0-phase22",
                    23: "0.19.0-phase23", 24: "0.20.0-phase24", 25: "0.21.0-phase25",
                    26: "0.22.0-phase26", 27: "0.23.0-phase27", 28: "0.24.0-phase28",
                    29: "0.25.0-phase29", 30: "0.26.0-phase30", 31: "0.27.0-phase31", 32: "0.28.0-phase32", 33: "0.29.0-phase33", 34: "0.30.0-phase34", 35: "0.31.0-phase35", 36: "0.32.0-phase36", 37: "0.33.0-phase37", 38: "0.34.0-phase38", 39: "0.35.0-phase39", 40: "0.36.0-phase40", 41: "0.37.0-phase41", 42: "0.38.0-phase42", 43: "0.39.0-phase43", 44: "0.40.0-phase44", 45: "0.41.0-phase45", 46: "0.42.0-phase46", 47: "0.43.0-phase47", 48: "0.44.0-phase48", 49: "0.45.0-phase49", 50: "0.46.0-phase50", 51: "0.47.0-phase51", 52: "0.48.0-phase52", 53: "0.49.0-phase53", 54: "0.50.0-phase54", 55: "0.51.0-phase55", 56: "0.52.0-phase56", 57: "0.53.0-phase57", 58: "0.54.0-phase58", 59: "0.55.0-phase59", 60: "0.56.0-phase60", 61: "0.57.0-phase61", 62: "0.58.0-phase62", 63: "0.59.0-phase63", 64: "0.60.0-phase64", 65: "0.61.0-phase65", 66: "0.62.0-phase66", 67: "0.63.0-phase67", 68: "0.64.0-phase68", 69: "0.65.0-phase69", 70: "0.66.0-phase70", 71: "0.67.0-phase71", 72: "0.68.0-phase72", 73: "0.69.0-phase73", 74: "0.70.0-phase74", 75: "0.71.0-phase75", 76: "0.72.0-phase76", 77: "0.73.0-phase77", 78: "0.74.0-phase78", 79: "0.75.0-phase79"}
RESIDENTS_THIRD_PARTY_NOTICE = '''Godot Engine (4.4.1) AStarGrid2D and SortArray behavior adaptation.
https://github.com/godotengine/godot/tree/4.4.1-stable/core/math/a_star_grid_2d.cpp
https://github.com/godotengine/godot/tree/4.4.1-stable/core/templates/sort_array.h

Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md).
Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL
THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS
IN THE SOFTWARE.
'''
MAX_FILES = 10000
MAX_FILE_BYTES = 1024 * 1024 * 1024  # One file may fill the whole package: resources.assets passed 512 MiB in 0.52.
MAX_TOTAL_BYTES = 1024 * 1024 * 1024
IDENTITY_FIELDS = {
    "schemaVersion", "phase", "previewVersion", "sourceCommit", "inputFingerprint",
    "editorVersion", "editorRevision", "target",
}
RUNTIME_FIELDS = {
    "identity", "success", "editorVersion", "graphicsDeviceType", "frames", "width",
    "height", "companyName", "productName", "captureMode", "gameSaveAccessed", "checks",
}
BASE_CHECKS = {
    "pinned_editor_version", "separate_test_identity", "release_player",
    "graphics_device_active", "orthographic_camera", "native_32px_tiles",
    "physics2d_query", "player_loop_60_frames", "startup_splash_finished",
    "window_1152x648", "rendered_image_available", "rendered_scene_palette",
    "rendered_grass_water_actor", "no_runtime_exceptions",
    "embedded_identity_consistent", "preview_version",
}
PRESENTATION_CHECKS = {
    "original_catalog_available", "native_source_pixels_exact", "native_animation_clips_available",
    "native_audio_available", "original_localization_exact", "original_font_available",
    "ninety_original_hair_styles", "twenty_four_original_clothing",
    "original_audio_playback_started", "gpu_original_pixels_exact", "animated_source_frames_change",
    "supplementary_source_glyphs_rendered",
    "native_animation_boundaries_exact",
    "gpu_premultiplied_pixels_exact",
}
FOUNDATION_CHECKS = {"foundation_runtime_verified"}
FOUNDATION_DETAIL_CHECKS = {
    "foundation_metadata_kind_document_context_lossless",
    "foundation_source_float64_oracle_strict",
    "foundation_world_checks_ran", "foundation_state_checks_ran", "foundation_session_checks_ran",
    "foundation_original_godot_oracle_available", "foundation_source_oracle_count",
    "foundation_world_37_maps_49758_tiles", "foundation_world_980_stable_slots",
    "foundation_all_221_source_documents_native_decoded",
    "foundation_native_physics_layers_and_player_foot",
    "foundation_native_godot_or_masks_real_contacts",
    "foundation_state_all_34_save_fields", "foundation_state_unknown_fields_lossless",
    "session_state_survives_transition", "session_missing_map_does_not_commit",
    "session_missing_arrival_does_not_commit",
} | {f"foundation_source_condition_{index}" for index in range(1, 27)} \
  | {f"foundation_source_clock_{index}" for index in range(1, 10)} \
  | {f"foundation_source_target_{index}" for index in range(1, 7)}
FOUNDATION_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
PLAYER_CHECKS = {"player_runtime_verified"}
PLAYER_DETAIL_CHECKS = {
    "player_motion_checks_ran", "player_input_checks_ran", "player_world_checks_ran",
    "player_motion_oracle_complete", "player_input_oracle_complete",
    "player_world_source_collision", "player_camera_bounds", "player_body_faces_movement",
    "player_aim_independent",
    "player_input_real_package_virtual_devices", "player_input_all_36_source_actions_native_bindings",
    "player_input_all_binding_releases_no_latched_action", "player_input_keyboard_diagonal_normalized",
    "player_input_opposite_directions_cancel", "player_input_original_ctrl_sprint_shift_roll",
    "player_input_16_original_circular_deadzone_vectors", "player_input_switch_threshold_and_mouse_drift",
    "player_input_held_controller_does_not_steal_mouse", "player_input_old_held_keyboard_requires_fresh_press",
    "player_input_switching_press_works_once_and_releases", "player_input_wheel_activates_mouse_and_scrolls",
    "player_input_right_stick_aim_and_ui_scroll", "player_input_original_cursor_context_policy",
    "player_input_controller_disconnect_reconnect", "player_input_one_selected_gamepad",
    "player_input_focus_loss_releases_without_ghost_resume", "player_input_rebind_swap_reservations_and_reset",
    "player_input_no_real_hardware_or_save_claim",
    "player_input_both_modifier_sides_preserved", "player_input_real_event_rebind_capture_and_cancel",
    "player_input_device_lifecycle_no_callback_errors",
    "player_motion_partial_last_sprint_step", "player_motion_delayed_exhaustion_recovery",
    "player_motion_equipment_reduction_never_refills", "player_motion_invalid_spend_restore_rejected",
    "player_motion_corrupt_stamina_clamped", "player_motion_blocked_sprint_uses_no_energy",
    "player_motion_body_facing_independent_of_crosshair", "player_motion_transition_stops_without_stamina_refill",
    "player_motion_pause_freezes_timers_and_stamina", "player_motion_input_lock_freezes_stamina",
    "player_motion_footsteps_distance_remainder_single_event", "player_motion_frame_cannot_be_applied_twice",
    "player_motion_nonfinite_delta_rejected", "player_motion_roll_safe_window_strict_boundary",
    "player_motion_stamina_exact_source_oracle", "player_motion_surfaces_exact_source_oracle",
    "player_motion_equipment_exact_source_oracle", "player_motion_velocity_facing_exact_source_oracle",
    "player_motion_roll_exact_source_oracle", "player_motion_transition_exact_source_oracle",
    "player_motion_float32_products_round_before_sum", "player_world_avatar_rendered_on_gpu",
    "player_world_three_preview_maps_load", "player_world_source_footsteps_play_after_actual_walk",
}
PLAYER_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
PERSISTENCE_CHECKS = {"persistence_runtime_verified"}
PERSISTENCE_DETAIL_CHECKS = {
    "persistence_save_model_checks_ran", "persistence_settings_checks_ran", "persistence_store_checks_ran",
    "persistence_save_source_oracle_complete", "persistence_settings_source_oracle_complete",
    "persistence_source_read_only", "persistence_atomic_failure_preserves_previous",
    "persistence_unknown_fields_lossless", "persistence_no_real_saves_accessed",
    "persistence_fixture_import_opens", "persistence_import_keeps_adventure", "persistence_restart_roundtrip",
    "persistence_cosmetic_corruption_archived", "persistence_settings_revision_saved",
    "persistence_original_state_not_replaced_by_preview", "persistence_repeated_import_idempotent",
    "persistence_stale_writer_rejected", "persistence_restore_previous_revision",
    "persistence_corrupt_pointer_not_silently_reset", "persistence_explicit_recovery_after_corruption",
    "persistence_source_target_separated", "persistence_profile_traversal_rejected",
    "persistence_archive_traversal_rejected", "persistence_package_content_damage_rejected",
    "persistence_concurrent_source_change_rejected", "persistence_plain_kind_is_data",
    "persistence_malformed_json_rejected", "persistence_revisions_and_pointer_backups_retained",
    "persistence_truncated_zip_does_not_crash_or_replace_active",
    "persistence_save_unknown_fields_retained", "persistence_save_legacy_flags_and_atlas_distinct",
    "persistence_save_new_adventure_flag_not_leaked", "persistence_save_global_meta_keys_merge_without_rewards",
    "persistence_save_malformed_imports_do_not_construct_partial_state",
    "persistence_settings_preferences_roundtrip", "persistence_settings_unknown_sections_bytes_retained",
    "persistence_settings_malformed_files_safe_defaults", "persistence_settings_legacy_shortcuts_avoid_existing_bindings",
    "persistence_settings_physical_keys_modifiers_retained", "persistence_settings_empty_bindings_retained",
    "persistence_settings_legacy_duplicate_bindings_retained", "persistence_settings_achievement_presence_semantics",
    "persistence_settings_no_object_instantiation", "persistence_settings_original_bytes_immutable",
    "persistence_settings_bounded_untrusted_config", "persistence_settings_imported_real_keyboard_modifiers",
    "persistence_settings_rebind_restore_notifications", "persistence_settings_import_cannot_remove_fixed_menu_controls",
}
PERSISTENCE_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
ROUTE_CHECKS = {"route_runtime_verified"}
ROUTE_DETAIL_CHECKS = {
    "route_model_checks_ran", "route_source_oracle_complete", "route_world_checks_ran",
    "route_village_home_forest_transitions", "route_transition_state_preserved",
    "route_inventory_ui_verified", "route_dialogue_ui_verified", "route_persistence_roundtrip",
    "route_no_real_saves_accessed",
    "route_quest_rewards_idempotent", "route_cat_calm_and_panic",
    "route_harvest_cooldowns_and_tools", "route_chest_atomic_rewards",
    "route_unknown_fields_retained", "route_rest_source_policy",
    "route_profiles_are_safe_copies", "route_save_failure_preserves_progress",
    "route_controller_navigation_verified",
    "route_inventory_sustained_right_stick_keeps_focus", "route_unconnected_exit_keeps_player_inside_map",
    "route_dialogue_reward_commits_coherently", "route_modal_actions_and_calm_paused",
    "route_invalid_transaction_preserves_state", "route_observer_failure_cannot_duplicate_rewards",
    "route_pickup_unique_claim_and_full_hearts",
    "route_source_gear_base", "route_source_gear_worn_pack", "route_source_gear_owned_not_worn",
    "route_source_gear_negative_speed",
    "route_original_art_source_nodes", "route_original_art_gpu_pixels_exact",
    "route_saved_home_layout_and_appearance_verified",
} | {"route_source_" + name for name in (
    "pim_accept", "pim_decline", "pim_cancel_unread", "bram_accept", "cat_wait_then_find",
    "cat_without_quest", "cat_panic", "cat_calm_interrupted", "pim_reward_once", "pim_reward_level",
    "pim_max_hearts", "chest_basic", "chest_owned_unique", "chest_partial_stack_refused", "chest_heart",
    "gather_active_cooldown", "gather_missing_tool", "gather_strong_tool", "gather_level_required",
    "gather_xp_cap", "rest_no_time_skip", "pickup_coin", "pickup_heart_full", "pickup_heart_hurt",
    "pickup_crystal", "pickup_item_full",
)}
ROUTE_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
WORLD_ACCESS_CHECKS = {"world_access_runtime_verified"}
WORLD_ACCESS_DETAIL_CHECKS = {
    "world_access_model_checks_ran", "world_access_source_oracle_complete",
    "world_access_all_37_maps_available", "world_access_original_quest_locks",
    "world_access_safe_arrivals", "world_access_native_portal_transitions",
    "world_access_original_art_preserved", "world_access_no_real_saves_accessed",
    "world_access_native_arrivals_fit", "world_access_no_fixture_state_injected",
    "world_access_visits_record_actual_37_maps", "world_access_native_locked_portals_stay_closed",
    "world_access_native_boats_free_and_validated", "world_access_native_boat_cancel_preserves_state",
    "world_access_native_boat_controller_navigation",
    "world_access_loaded_area_retained", "world_access_native_checks_ran",
    "world_access_failed_travel_is_atomic", "world_access_native_gate_key_and_collision",
    "world_access_native_workshop_door_and_return",
    "world_access_native_multidest_ferries", "world_access_native_independent_heat_refresh",
    "world_access_native_earned_seal_opens",
    "world_access_source_all_162_snapshots", "world_access_source_portal_conditions",
    "world_access_source_gate_conditions", "world_access_source_safe_arrivals",
    "world_access_source_safe_spawn_search", "world_access_source_boat_routes",
    "world_access_no_fixture_progress_applied", "world_access_unknown_fields_retained",
    "world_access_gate_transaction_idempotent", "world_access_tide_occupied_bank_safe",
    "world_access_seal_earned_timing", "world_access_independent_earned_restoration",
    "world_access_unknown_conditions_fail_closed",
    "world_access_defeated_source_actors_stay_absent",
    *("world_access_source_case_" + name for name in (
        "gate_no_key", "gate_key", "gate_open_not_interactable", "conditions_fresh",
        "conditions_iron_main", "conditions_both_targets", "boat_distance_0", "boat_distance_6400",
        "boat_distance_6401", "boat_forged_target", "seal_unearned", "seal_earned_timing",
        "tide_occupied_then_released", "world_legacy_migrations", "world_migrations_idempotent")),
    "world_art_all_registered_maps", "world_art_snapshot_variants_available",
    "world_art_native_rgba_exact", "world_art_gpu_pixels_exact", "world_render_all_37_source_maps",
}
WORLD_ACCESS_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
INVENTORY_CHECKS = {"inventory_runtime_verified"}
INVENTORY_DETAIL_CHECKS = {
    "inventory_model_source_equivalence", "inventory_model_atomic_and_unique_rewards",
    "inventory_native_checks_ran", "inventory_native_pickups_and_chests",
    "inventory_native_home_storage_roundtrip", "inventory_native_coastal_storage_roundtrip",
    "inventory_native_keyboard_mouse_navigation", "inventory_native_controller_navigation",
    "inventory_native_potion_hotkeys",
    "inventory_native_sustained_right_stick_keeps_focus", "inventory_native_input_owner_switch",
    "inventory_native_save_reload_preserves_inventory", "inventory_failed_transfer_is_atomic",
    "inventory_unknown_fields_retained", "inventory_no_real_saves_accessed",
    "inventory_item_receipts_pause_in_menus", "inventory_item_receipts_separate_message_lane",
    "inventory_ui_search_shared", "inventory_ui_category_sort_favorites",
    "inventory_ui_home_coast_capacities", "inventory_ui_controller_selection_visible",
    "inventory_ui_right_stick_scroll", "inventory_ui_focus_actions",
    "inventory_ui_input_device_exclusivity", "inventory_ui_responsive_layout",
    "inventory_ui_original_item_icons", "inventory_ui_four_native_captures",
    "inventory_ui_confirmation_cancel_atomic", "inventory_ui_search_shortcut_isolation",
    "inventory_native_all_37_map_loot", "inventory_native_chest_and_pickup_art_updates",
    "inventory_native_consumables_and_stamina", "inventory_native_failed_chest_keeps_all_rewards",
    "inventory_native_favorites_bulk_preserved", "inventory_native_full_pickups_remain",
    "inventory_native_groundloot_refresh_retained", "inventory_native_home_chest_inside_house",
    "inventory_native_key_items_retained", "inventory_native_local_storage_supplies",
    "inventory_native_magnetic_all_items", "inventory_native_owned_unique_chest_reward",
    "inventory_native_receipt_feed_bounded", "inventory_native_storage_capacities",
    "inventory_native_unique_pickup_once",
}
INVENTORY_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
PROGRESSION_CHECKS = {"progression_runtime_verified"}
PROGRESSION_DETAIL_CHECKS = {
    "progression_model_source_equivalence", "progression_native_checks_ran",
    "progression_no_real_saves_accessed",
    "progression_model_atomic_rewards", "progression_model_owned_cosmetic_and_upgrade_safety",
    "progression_ui_stats_readable", "progression_ui_all_slots", "progression_ui_compare_and_confirm",
    "progression_ui_hair_clothing_layers", "progression_ui_controller_selection_visible",
    "progression_ui_sustained_right_stick", "progression_ui_input_owner_switch",
    "progression_ui_responsive_layout", "progression_ui_four_native_captures",
    "progression_ui_browsing_is_readonly", "progression_ui_upgrade_confirmation",
    "progression_ui_character_entry",
    "progression_native_xp_rewards_once", "progression_native_reload_does_not_reward_levels",
    "progression_native_quest_xp_main_and_repeat", "progression_native_arena_exclusion",
    "progression_native_all_equipment_slots_apply", "progression_native_removed_gear_reconciles_capacity",
    "progression_native_gather_and_magnet_bonuses", "progression_native_gear_browsing_pure",
    "progression_native_greta_original_dialogue_upgrades", "progression_native_forge_proximity_and_no_free_star",
    "progression_native_forge_rechecks_complete_cost", "progression_native_source_gear_upgrades",
    "progression_native_all_hair_and_clothing_layers", "progression_native_cosmetic_stats_and_shared_layer_order",
    "progression_native_save_reload_preserves_selections",
}
PROGRESSION_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
COMBAT_CHECKS = {"combat_runtime_verified"}
COMBAT_DETAIL_CHECKS = {
    'combat_encounter_source_equivalence',
    'combat_encounter_source_family_coverage',
    'combat_encounter_source_projectile_pillar_guardian_coverage',
    'combat_model_atomic_and_unknown_safety',
    'combat_model_source_equivalence',
    'combat_native_all_maps_original_placements',
    'combat_native_arrows_fly_over_original_water',
    'combat_native_bow_consumes_one_hits_monster',
    'combat_native_cancelled_bow_keeps_ammunition',
    'combat_native_combo_spends_shared_stamina',
    'combat_native_controller_technique_modifier',
    'combat_native_cover_precedes_arrow_target',
    'combat_native_death_keeps_last_safe_inventory',
    'combat_native_defeat_rewards_once',
    'combat_native_devices_remain_exclusive',
    'combat_native_empty_quiver_no_free_projectile',
    'combat_native_existing_tool_requirements',
    'combat_native_facing_follows_movement',
    'combat_native_four_rendered_captures',
    'combat_native_guardian_phases_delayed_reward',
    'combat_native_guardian_reward_chest_exists',
    'combat_native_guardian_reward_once',
    'combat_native_guardian_source_intro',
    'combat_native_hurt_invulnerability_knockback',
    'combat_native_keyboard_and_controller_actions',
    'combat_native_king_victory_saves_safe_village',
    'combat_native_melee_hits_actual_actor',
    'combat_native_menu_cancels_preparation',
    'combat_native_peaceful_wildlife_no_contact_damage',
    'combat_native_retry_heals_retains_unknowns',
    'combat_native_roll_cancels_and_protects',
    'combat_native_sword_shatters_hostile_projectile',
    'combat_native_technique_slows_and_blocks_sprint',
    'combat_native_towns_keep_source_enemy_population',
    'combat_native_training_no_loot_or_xp',
    'combat_no_personal_saves_used',
    'combat_shared_state_motor_energy',
}
COMBAT_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
STORY_CHECKS = {"story_runtime_verified"}
# The final set is frozen from genuine native callback literals before building.
STORY_DETAIL_CHECKS = {
    'story_model_ordered_actions_and_unknown_safety',
    'story_model_source_equivalence',
    'story_native_consequence_rendered',
    'story_native_context_services_no_fake_rewards',
    'story_native_echo_sequence_and_quiet_guard',
    'story_native_full_catalog_npc_visible',
    'story_native_full_rest_stamina',
    'story_native_greta_intro_reward_once',
    'story_native_memorial_choice_reward_once',
    'story_native_memorial_context_guard',
    'story_native_new_profile_isolated',
    'story_native_opening_tool_and_interrupt',
    'story_native_opening_water_once',
    'story_native_quest_focus_persists',
    'story_native_reload_unknowns_no_rewards',
    'story_native_source_object_oracle',
    'story_native_trigger_actions_in_order',
    'story_native_world_consequence_refresh',
    'story_no_personal_saves_used',
    'story_ui_all_source_text_layouts',
    'story_ui_controller_choice_navigation',
    'story_ui_controller_journal_scroll',
    'story_ui_follow_is_explicit',
    'story_ui_input_owner_exclusivity',
    'story_ui_journal_details_focus',
    'story_ui_mouse_dialogue_interaction',
    'story_ui_nl_en_responsive_layouts',
    'story_ui_opening_input_guard',
    'story_ui_reveal_then_advance',
    'story_ui_source_typewriter',
    'story_ui_three_rendered_captures',
    'story_ui_translation_before_format',
}
STORY_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
RESIDENTS_CHECKS = {"residents_runtime_verified", "automated_audio_silent"}
RESIDENTS_DETAIL_CHECKS = {
    "residents_ui_style2_kitchen_pixel_grid",
    "residents_motion_source_equivalence", "residents_motion_boundaries_and_pause",
    "residents_social_source_equivalence", "residents_social_ordered_actions_and_unknown_safety",
    "residents_native_shared_state_and_profile", "residents_native_village_motion_targets",
    "residents_native_moving_feet_no_old_anchor", "residents_native_pause_and_dialogue_freeze",
    "residents_native_same_map_refresh_retains_actors", "residents_native_daytime_route_change",
    "residents_native_dynamic_memory_spawn", "residents_native_memory_motion_and_player_occupancy",
    "residents_native_memory_interaction_and_book", "residents_native_basket_tools_and_interruption",
    "residents_native_basket_reward_once", "residents_native_net_ordered_actions_once",
    "residents_native_kitchen_shared_state", "residents_native_kitchen_keyboard_controller_mouse",
    "residents_native_kitchen_nl_en_responsive_layout", "residents_native_supper_guests_and_share",
    "residents_native_reload_no_duplicate_rewards", "residents_native_four_rendered_captures",
    "residents_no_personal_saves_used",
}
RESIDENTS_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
PROFESSIONS_CHECKS = {"professions_runtime_verified", "automated_audio_silent"}
PROFESSIONS_DETAIL_CHECKS = {
    "professions_model_source_equivalence", "professions_catalog_complete",
    "professions_browsing_is_pure_and_keeps_unknown_fields", "professions_refusals_change_nothing",
    "professions_reentrant_listeners_cannot_duplicate", "professions_native_shared_state_and_profile",
    "professions_native_timed_harvest_and_cooldown", "professions_native_tool_gate_and_first_axe",
    "professions_native_book_goal_and_recipe", "professions_native_book_keyboard_and_controller",
    "professions_native_book_nl_en_responsive_layout", "professions_native_workplace_and_notes_once",
    "professions_native_shop_rows_and_purchase", "professions_native_fishing_rod_gate",
    "professions_native_fishing_catch_once", "professions_native_reload_keeps_progress_without_duplicates",
    "professions_native_three_rendered_captures", "professions_no_personal_saves_used",
    "professions_ui_style2_pixel_grid", "professions_ui_style2_book_grid_all_sizes", "professions_ui_style2_glyph_coverage",
    "professions_ui_style2_no_default_skin",
}
PROFESSIONS_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
HOME_CHECKS = {"home_runtime_verified", "automated_audio_silent"}
HOME_DETAIL_CHECKS = {
    "home_model_source_equivalence", "home_catalog_complete", "home_designing_is_pure",
    "home_refusals_change_nothing", "home_apply_keeps_unrelated_fields", "home_native_shared_state_and_profile",
    "home_native_bed_menu_rest_and_design", "home_native_house_blocked_route_refused",
    "home_native_house_cancel_discards", "home_native_house_design_apply_rebuilds_room",
    "home_native_designer_keyboard_and_controller", "home_native_designer_nl_en_responsive_layout",
    "home_native_yard_paths_fence_and_gate", "home_native_yard_gate_opens_and_closes",
    "home_native_yard_station_move_store_and_expand", "home_native_reload_keeps_house_and_yard",
    "home_native_three_rendered_captures", "home_no_personal_saves_used",
    "home_ui_style2_menu_and_yard_pixels", "home_ui_style2_designer_pixels",
}
HOME_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
FARM_CHECKS = {"farm_runtime_verified", "automated_audio_silent"}
FARM_DETAIL_CHECKS = {
    "farm_model_source_equivalence", "farm_catalog_complete", "farm_reading_is_pure",
    "farm_refusals_change_nothing", "farm_grows_on_active_time_only",
    "farm_dry_crop_waits_and_keeps_unrelated_fields", "farm_native_shared_state_and_profile",
    "farm_native_guide_supplies_and_seed_book", "farm_native_channel_soil_and_planting",
    "farm_native_growth_on_active_time_and_harvest", "farm_native_apple_tree_crown_and_trunk",
    "farm_native_keyboard_and_controller_work", "farm_native_menus_nl_en_responsive_layout",
    "farm_native_compost_wine_and_honey", "farm_native_fertilize_harvest_all_and_help",
    "farm_native_reload_keeps_garden", "farm_native_water_types_named", "farm_native_wild_grapes",
    "farm_native_three_rendered_captures", "farm_no_personal_saves_used",
    "farm_ui_style2_pixel_menus",
}
FARM_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
AREAS_CHECKS = {"areas_runtime_verified", "automated_audio_silent"}
AREAS_DETAIL_CHECKS = {
    "areas_native_shared_state_and_profile", "areas_native_sluices_drain_the_marsh",
    "areas_native_winch_repairs_the_bridge", "areas_native_mirrors_core_and_powder",
    "areas_native_brazier_is_fuelled_and_defended", "areas_native_hot_spring_restores_a_heart",
    "areas_native_desert_water_heat_and_spring", "areas_native_windy_pass_rope_and_chart",
    "areas_native_reed_archive_order", "areas_native_resonance_trial_three_waves",
    "areas_native_arena_win_forfeit_and_defeat", "areas_native_coast_log_evidence_and_deduction",
    "areas_native_tide_wheel_and_shell_keeper", "areas_native_workshop_furniture_and_shore_line",
    "areas_native_bow_targets_and_shooting_range", "areas_native_ferry_and_coast_overview",
    "areas_native_reload_keeps_choices", "areas_native_three_rendered_captures",
    "areas_no_personal_saves_used",
    "areas_ui_style2_coast_menus",
}
AREAS_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
ATMOSPHERE_CHECKS = {"atmosphere_runtime_verified", "automated_audio_silent"}
ATMOSPHERE_DETAIL_CHECKS = {
    "atmosphere_native_shared_state_and_profile",
    "atmosphere_native_hour_colours_follow_source",
    "atmosphere_native_night_is_darker_and_lamps_glow",
    "atmosphere_native_caves_dark_and_interiors_plain",
    "atmosphere_native_weather_follows_map_and_clock",
    "atmosphere_native_ambience_follows_climate_and_hour",
    "atmosphere_native_atlas_regions_names_and_steps",
    "atmosphere_native_fast_travel_between_altars",
    "atmosphere_native_achievements_unlock_and_announce",
    "atmosphere_native_bestiary_known_and_hidden",
    "atmosphere_native_language_volume_and_mute",
    "atmosphere_native_keys_open_map_and_books",
    "atmosphere_native_reload_keeps_records",
    "atmosphere_native_three_rendered_captures",
    "atmosphere_no_personal_saves_used",
    "atmosphere_ui_style2_atlas_pixel_grid", "atmosphere_ui_style2_records_pixel_grid",
}
ATMOSPHERE_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks"}
COMPLETION_CHECKS = {"completion_runtime_verified", "automated_audio_silent"}
COMPLETION_DETAIL_CHECKS = {
    "completion_export_roundtrip_empty_old_save",
    "completion_export_roundtrip_legacy_flags_presence",
    "completion_export_roundtrip_explicit_visits_no_inference",
    "completion_export_roundtrip_negative_day_and_fractionals",
    "completion_export_roundtrip_unknown_future_fields",
    "completion_export_roundtrip_nested_invalid_types",
    "completion_export_roundtrip_farms_and_production",
    "completion_export_roundtrip_house_invalid_overlap",
    "completion_export_roundtrip_yard_invalid_crop_overlap",
    "completion_export_roundtrip_records_talk_and_stats",
    "completion_export_roundtrip_gear_clothing_appearance",
    "completion_export_roundtrip_profession_cooldowns",
    "completion_export_roundtrip_bounded_storage",
    "completion_export_roundtrip_current_full_roundtrip",
    "completion_export_roundtrip_house_valid_custom",
    "completion_export_roundtrip_house_invalid_identifier",
    "completion_export_roundtrip_yard_valid_paths",
    "completion_export_roundtrip_yard_all_stations_stored",
    "completion_export_roundtrip_raw_version_object",
    "completion_export_roundtrip_numeric_conversion",
    "completion_export_roundtrip_exact_day_boundary",
    "completion_export_roundtrip_malformed_nested_values",
    "completion_export_roundtrip_json_integer_precision_positive",
    "completion_export_roundtrip_json_integer_precision_negative",
    "completion_export_godot_loaded_empty_old_save",
    "completion_export_godot_loaded_legacy_flags_presence",
    "completion_export_godot_loaded_explicit_visits_no_inference",
    "completion_export_godot_loaded_negative_day_and_fractionals",
    "completion_export_godot_loaded_unknown_future_fields",
    "completion_export_godot_loaded_nested_invalid_types",
    "completion_export_godot_loaded_farms_and_production",
    "completion_export_godot_loaded_house_invalid_overlap",
    "completion_export_godot_loaded_yard_invalid_crop_overlap",
    "completion_export_godot_loaded_records_talk_and_stats",
    "completion_export_godot_loaded_gear_clothing_appearance",
    "completion_export_godot_loaded_profession_cooldowns",
    "completion_export_godot_loaded_bounded_storage",
    "completion_export_godot_loaded_current_full_roundtrip",
    "completion_export_godot_loaded_house_valid_custom",
    "completion_export_godot_loaded_house_invalid_identifier",
    "completion_export_godot_loaded_yard_valid_paths",
    "completion_export_godot_loaded_yard_all_stations_stored",
    "completion_export_godot_loaded_raw_version_object",
    "completion_export_godot_loaded_numeric_conversion",
    "completion_export_godot_loaded_exact_day_boundary",
    "completion_export_godot_loaded_malformed_nested_values",
    "completion_export_godot_loaded_json_integer_precision_positive",
    "completion_export_godot_loaded_json_integer_precision_negative",
    "completion_export_all_original_cases",
    "completion_export_reports_unknown_fields",
    "completion_export_lists_achievements",
    "completion_export_refuses_incomplete_state",
    "completion_native_shared_state_and_profile",
    "completion_native_frame_time_within_budget",
    "completion_native_long_session_through_all_maps",
    "completion_native_ending_epilogue_numbers_and_credits",
    "completion_native_finished_round_remembers_best_gear",
    "completion_native_export_folder_for_godot",
    "completion_native_reload_keeps_completion",
    "completion_native_new_game_plus_best_gear_stronger_enemies",
    "completion_native_three_rendered_captures",
    "completion_no_personal_saves_used",
}
COMPLETION_FIELDS = {"schemaVersion", "identity", "success", "gameSaveAccessed", "checks", "frameMaps", "frameAverageMs",
                     "frameSlowestMs", "sessionMaps", "sessionSimulatedMinutes", "sessionErrors", "sessionMemoryGrowthMb"}
COMPLETION_FRAME_BUDGET_MS = 33.4
# Added by the finishing round; the phase 22 download stays verifiable without it.
FINISH_DETAIL_CHECKS = {"completion_native_title_intro_and_hearts"}
# Added with version 0.20; earlier downloads stay verifiable without them.
EXPANSION_DETAIL_CHECKS = {"completion_native_unity_owned_content_layer", "completion_native_moving_water",
                           "completion_native_game_identity"}
# Added with version 0.21.
FEEL_DETAIL_CHECKS = {"completion_native_sparks_rings_camera_lead_and_rumble"}
# Added with version 0.22.
LIVING_DETAIL_CHECKS = {"completion_native_living_world_life_footprints_and_fish"}
# Added with version 0.23.
SETTINGS_DETAIL_CHECKS = {"completion_native_settings_screen_and_switches"}
# Added with version 0.24.
STORY_LAYER_DETAIL_CHECKS = {"completion_native_unity_owned_dialogue_quest_and_talk"}
# Added with version 0.25.
STYLE_DETAIL_CHECKS = {"completion_native_warm_story_look_and_figure_outlines"}
# Added with version 0.26.
PIXEL_DETAIL_CHECKS = {"completion_native_pixel_picture_whole_multiples_and_sheets", "ui_style2_glyph_coverage", "ui_style2_no_default_skin", "ui_style2_pixel_grid"}
# Added with version 0.27.
TERRAIN_DETAIL_CHECKS = {"completion_native_pixel_terrain_joins_grass_path_and_water"}
# Added with version 0.28.
OBJECT_DETAIL_CHECKS = {"completion_native_pixel_objects_trees_houses_and_bridge"}
# Added with version 0.29.
LOOSE_DETAIL_CHECKS = {"completion_native_pixel_loose_landmarks_lanterns_and_signs"}
# Added with version 0.30.
HERO_DETAIL_CHECKS = {"completion_native_pixel_hero_four_directions"}
# Added with version 0.31.
PEOPLE_DETAIL_CHECKS = {"completion_native_pixel_villagers_new_figures"}
# Added with version 0.32.
FOES_DETAIL_CHECKS = {"completion_native_pixel_first_creatures"}
REQUIRED_FILES = {
    "BlueMapUnityProbe.exe", "UnityPlayer.dll", "UnityCrashHandler64.exe",
    "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
    "MonoBleedingEdge/EmbedRuntime/MonoPosixHelper.dll",
    "BlueMapUnityProbe_Data/Managed/Assembly-CSharp.dll",
    "BlueMapUnityProbe_Data/Managed/mscorlib.dll", "BlueMapUnityProbe_Data/app.info",
    "BlueMapUnityProbe_Data/boot.config", "BlueMapUnityProbe_Data/globalgamemanagers",
    "BlueMapUnityProbe_Data/level0", "BUILD-IDENTITY.json", "RUNTIME-CHECKS.json",
    "LEESMIJ.txt", "FILES.json",
}
PLAYER_INPUT_DLL = "BlueMapUnityProbe_Data/Managed/Unity.InputSystem.dll"
PE_FILES = {
    "BlueMapUnityProbe.exe", "UnityPlayer.dll", "UnityCrashHandler64.exe",
    "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
    "MonoBleedingEdge/EmbedRuntime/MonoPosixHelper.dll",
}
PLAYER_ROOTS = {
    "BlueMapUnityProbe.exe", "UnityPlayer.dll", "UnityCrashHandler64.exe",
    "MonoBleedingEdge", "BlueMapUnityProbe_Data", "D3D12",
    "BlueMapQuest.exe", "BlueMapQuest_Data",
}
# From this phase on the player is the game itself and carries its own name; earlier downloads keep the probe name.
GAME_PHASE = 24
PROBE_NAME, PROBE_COMPANY, GAME_NAME, GAME_COMPANY = "BlueMapUnityProbe", "BlueMapMigrationTests", "BlueMapQuest", "BlueMap"


def player_name(identity: dict) -> str:
    return GAME_NAME if identity["phase"] >= GAME_PHASE else PROBE_NAME


def company_name(identity: dict) -> str:
    return GAME_COMPANY if identity["phase"] >= GAME_PHASE else PROBE_COMPANY


def named(value, identity: dict):
    """A path or a set of paths with the program name that belongs to this build."""
    if isinstance(value, str):
        return value.replace(PROBE_NAME, player_name(identity))
    return {name.replace(PROBE_NAME, player_name(identity)) for name in value}
METADATA_FILES = {"BUILD-IDENTITY.json", "RUNTIME-CHECKS.json", "FOUNDATION-CHECKS.json",
                  "PLAYER-CHECKS.json", "PERSISTENCE-CHECKS.json", "ROUTE-CHECKS.json", "WORLD-ACCESS-CHECKS.json",
                  "INVENTORY-CHECKS.json", "PROGRESSION-CHECKS.json", "COMBAT-CHECKS.json", "STORY-CHECKS.json", "RESIDENTS-CHECKS.json", "PROFESSIONS-CHECKS.json", "HOME-CHECKS.json", "FARM-CHECKS.json", "AREAS-CHECKS.json", "ATMOSPHERE-CHECKS.json", "COMPLETION-CHECKS.json", "FILES.json", "LEESMIJ.txt"}
PRIVATE_SUFFIXES = {".log", ".dmp", ".ulf", ".lic", ".license", ".pfx", ".p12", ".pem", ".key"}
GAME_SAVE_NAMES = {"savegame.cfg", "savegame.json", "meta.cfg", "ng_plus.cfg",
                   "controls.cfg", "settings.cfg"}
WINDOWS_RESERVED = {"CON", "PRN", "AUX", "NUL"} | {
    f"{prefix}{number}" for prefix in ("COM", "LPT") for number in range(1, 10)
}


class PackageError(RuntimeError):
    """A package, identity, runtime proof, or trusted receipt is invalid."""


def require(condition: bool, message: str) -> None:
    if not condition:
        raise PackageError(message)


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def _unique_object(pairs: list[tuple[str, object]]) -> dict:
    value = {}
    for key, item in pairs:
        require(key not in value, "JSON contains a duplicate key")
        value[key] = item
    return value


def _json(raw: bytes, label: str) -> dict:
    try:
        value = json.loads(raw.decode("utf-8"), object_pairs_hook=_unique_object)
    except (ValueError, UnicodeError) as error:
        raise PackageError(f"Invalid JSON: {label}") from error
    require(isinstance(value, dict), f"Expected JSON object: {label}")
    return value


def _json_bytes(value: dict) -> bytes:
    return (json.dumps(value, indent=2, sort_keys=True, ensure_ascii=False) + "\n").encode("utf-8")


def validate_identity(identity: dict) -> None:
    require(isinstance(identity, dict) and set(identity) == IDENTITY_FIELDS,
            "Build identity has missing or unexpected fields")
    require(type(identity["schemaVersion"]) is int and identity["schemaVersion"] == 1,
            "Unsupported build identity schema")
    require(type(identity["phase"]) is int and identity["phase"] in PREVIEW_VERSIONS,
            "This verifier requires an explicitly supported technical preview phase")
    require(identity["previewVersion"] == PREVIEW_VERSIONS[identity["phase"]], "Wrong technical preview version")
    require(isinstance(identity["sourceCommit"], str) and
            re.fullmatch(r"[0-9a-f]{40}", identity["sourceCommit"]) is not None and
            identity["sourceCommit"] != "0" * 40,
            "Build sourceCommit must be a full lowercase Git commit")
    require(isinstance(identity["inputFingerprint"], str) and
            re.fullmatch(r"[0-9a-f]{64}", identity["inputFingerprint"]) is not None and
            identity["inputFingerprint"] != "0" * 64,
            "Build inputFingerprint must be a full lowercase SHA256")
    require(identity["editorVersion"] == EDITOR_VERSION and
            identity["editorRevision"] == EDITOR_REVISION,
            "Build identity does not use the pinned Unity Editor")
    require(identity["target"] == "StandaloneWindows64", "Wrong preview target")


def archive_root(identity: dict) -> str:
    validate_identity(identity)
    return f"BlueMapUnityPreview-phase-{identity['phase']:02d}-" + identity["sourceCommit"][:8]


def package_filename(identity: dict) -> str:
    return archive_root(identity) + "-Windows-x64.zip"


def _safe_path(name: str) -> str:
    require(isinstance(name, str) and bool(name) and len(name) <= 1024,
            "Package member path is empty or too long")
    require(not any(ord(char) < 32 or ord(char) == 127 or char in '\\:<>"|?*' for char in name),
            "Package member has unsafe Windows path characters")
    parts = name.split("/")
    require(all(part and part not in {".", ".."} and not part.endswith((" ", "."))
                for part in parts), "Package member path is not relative and normalized")
    require(all(part.split(".")[0].upper() not in WINDOWS_RESERVED for part in parts),
            "Package member uses a reserved Windows filename")
    return unicodedata.normalize("NFC", name).casefold()


def _public_path(relative: str) -> None:
    _safe_path(relative)
    parts = relative.split("/")
    require(parts[0] in PLAYER_ROOTS or relative in METADATA_FILES,
            "Unexpected file outside the technical player's allowed runtime roots")
    require(Path(relative).suffix.lower() not in PRIVATE_SUFFIXES,
            "Private log, dump, credential or activation file is not allowed")
    require(parts[-1].casefold() not in GAME_SAVE_NAMES, "Existing game save/config file is not allowed")
    require(not any(part.casefold() in {"private-logs", "logs", "licenses", "license",
                                        "library", "temp", "usersettings"} or
                    part.casefold().startswith("unitylicense") for part in parts),
            "Private build or licensing directory is not allowed")


def _validate_checks(checks: object) -> list[dict]:
    require(isinstance(checks, list) and len(checks) >= len(BASE_CHECKS),
            "Runtime proof does not include the full probe checks")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"},
                "Malformed runtime check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid runtime check name")
        require(name not in names and check["passed"] is True,
                "Runtime checks contain a duplicate or a failed check")
        names.add(name)
    require(BASE_CHECKS <= names, "A required rendered-player check is missing")
    return checks


def _validate_runtime(result: dict, identity: dict) -> None:
    require(isinstance(result, dict) and set(result) == RUNTIME_FIELDS,
            "Runtime report has missing or unexpected fields")
    require(result["identity"] == identity, "Runtime embedded identity differs from package identity")
    require(result["success"] is True and result["gameSaveAccessed"] is False,
            "Runtime proof failed or accessed existing game saves")
    require(result["editorVersion"] == EDITOR_VERSION and
            result["companyName"] == company_name(identity) and
            result["productName"] == player_name(identity), "Wrong isolated-player runtime identity")
    require(result["captureMode"] == "Camera.Render to GPU RenderTexture; window overlay excluded",
            "Runtime proof did not use the verified camera capture")
    require(type(result["frames"]) is int and result["frames"] >= 60,
            "Runtime did not render enough frames")
    require(type(result["width"]) is int and type(result["height"]) is int and
            (result["width"], result["height"]) == (1152, 648), "Runtime image has the wrong dimensions")
    require(result["graphicsDeviceType"] in {"Direct3D11"},
            "Runtime did not use the pinned real graphics device")
    _validate_checks(result["checks"])
    if identity["phase"] >= 6:
        require(PRESENTATION_CHECKS <= {check["name"] for check in result["checks"]},
                f"Phase {identity['phase']} presentation proof is incomplete")
    if identity["phase"] >= 7:
        require(FOUNDATION_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 7 foundation runtime proof is incomplete")
    if identity["phase"] >= 8:
        require(PLAYER_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 8 player runtime proof is incomplete")
    if identity["phase"] >= 9:
        require(PERSISTENCE_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 9 persistence runtime proof is incomplete")
    if identity["phase"] >= 10:
        require(ROUTE_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 10 route runtime proof is incomplete")
    if identity["phase"] >= 11:
        require(WORLD_ACCESS_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 11 world access runtime proof is incomplete")
    if identity["phase"] >= 12:
        require(INVENTORY_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 12 inventory runtime proof is incomplete")
    if identity["phase"] >= 13:
        require(PROGRESSION_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 13 progression runtime proof is incomplete")
    if identity["phase"] >= 14:
        require(COMBAT_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 14 combat runtime proof is incomplete")
    if identity["phase"] >= 15:
        require(STORY_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 15 story runtime proof is incomplete")
    if identity["phase"] >= 16:
        require(RESIDENTS_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 16 residents runtime proof is incomplete")
    if identity["phase"] >= 17:
        require(PROFESSIONS_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 17 professions runtime proof is incomplete")
    if identity["phase"] >= 18:
        require(HOME_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 18 home runtime proof is incomplete")
    if identity["phase"] >= 19:
        require(FARM_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 19 farm runtime proof is incomplete")
    if identity["phase"] >= 20:
        require(AREAS_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 20 areas runtime proof is incomplete")
    if identity["phase"] >= 21:
        require(ATMOSPHERE_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 21 atmosphere runtime proof is incomplete")
    if identity["phase"] >= 22:
        require(COMPLETION_CHECKS <= {check["name"] for check in result["checks"]},
                "Phase 22 completion runtime proof is incomplete")


def validate_foundation(result: dict, identity: dict) -> None:
    """Bind every foundation witness to this exact isolated player build."""
    require(isinstance(result, dict) and set(result) == FOUNDATION_FIELDS,
            "Phase 7 foundation proof has missing or unexpected fields")
    require(result.get("schemaVersion") == 1 and type(result.get("schemaVersion")) is int,
            "Unsupported foundation proof schema")
    require(result.get("identity") == identity, "Foundation embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Foundation proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and len(checks) >= 10, "Foundation detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"},
                "Malformed foundation detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid foundation detail check name")
        require(name not in names and check["passed"] is True,
                "Foundation detail checks contain a duplicate or a failed check")
        names.add(name)
    require(FOUNDATION_DETAIL_CHECKS <= names, "Required foundation world/state/session checks are missing")


def validate_player(result: dict, identity: dict) -> None:
    """Require the native player witnesses, anchored to this isolated build."""
    require(isinstance(result, dict) and set(result) == PLAYER_FIELDS,
            "Phase 8 player proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported player proof schema")
    require(result.get("identity") == identity, "Player embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Player proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Player detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"},
                "Malformed player detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid player detail check name")
        require(name not in names and check["passed"] is True,
                "Player detail checks contain a duplicate or a failed check")
        names.add(name)
    require(PLAYER_DETAIL_CHECKS <= names, "Required player motion/input/world checks are missing")


def validate_persistence(result: dict, identity: dict) -> None:
    """Require isolated save/settings fixtures and safe storage witnesses."""
    require(isinstance(result, dict) and set(result) == PERSISTENCE_FIELDS,
            "Phase 9 persistence proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported persistence proof schema")
    require(result.get("identity") == identity,
            "Persistence embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Persistence proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Persistence detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"},
                "Malformed persistence detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid persistence detail check name")
        require(name not in names and check["passed"] is True,
                "Persistence detail checks contain a duplicate or a failed check")
        names.add(name)
    require(PERSISTENCE_DETAIL_CHECKS <= names,
            "Required persistence save/settings/store checks are missing")


def validate_route(result: dict, identity: dict) -> None:
    """Require a playable route witness from the exact isolated native build."""
    require(isinstance(result, dict) and set(result) == ROUTE_FIELDS,
            "Phase 10 route proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported route proof schema")
    require(result.get("identity") == identity, "Route embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Route proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Route detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed route detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid route detail check name")
        require(name not in names and check["passed"] is True,
                "Route detail checks contain a duplicate or a failed check")
        names.add(name)
    require(ROUTE_DETAIL_CHECKS <= names, "Required playable route checks are missing")


def validate_world_access(result: dict, identity: dict) -> None:
    """Require the original entrances and world travel to run in this exact player."""
    require(isinstance(result, dict) and set(result) == WORLD_ACCESS_FIELDS,
            "Phase 11 world access proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported world access proof schema")
    require(result.get("identity") == identity, "World access embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "World access proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "World access detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed world access detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid world access detail check name")
        require(name not in names and check["passed"] is True,
                "World access detail checks contain a duplicate or a failed check")
        names.add(name)
    require(WORLD_ACCESS_DETAIL_CHECKS <= names, "Required world access checks are missing")


def validate_inventory(result: dict, identity: dict) -> None:
    """Bind original inventory, loot and storage behavior to this exact player."""
    require(isinstance(result, dict) and set(result) == INVENTORY_FIELDS,
            "Phase 12 inventory proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported inventory proof schema")
    require(result.get("identity") == identity, "Inventory embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Inventory proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Inventory detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed inventory detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid inventory detail check name")
        require(name not in names and check["passed"] is True,
                "Inventory detail checks contain a duplicate or a failed check")
        names.add(name)
    require(INVENTORY_DETAIL_CHECKS <= names, "Required inventory checks are missing")


def validate_progression(result: dict, identity: dict) -> None:
    """Bind original experience, equipment, appearance and upgrades to this player."""
    require(isinstance(result, dict) and set(result) == PROGRESSION_FIELDS,
            "Phase 13 progression proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported progression proof schema")
    require(result.get("identity") == identity, "Progression embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Progression proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Progression detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed progression detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid progression detail check name")
        require(name not in names and check["passed"] is True,
                "Progression detail checks contain a duplicate or a failed check")
        names.add(name)
    require(PROGRESSION_DETAIL_CHECKS <= names, "Required progression checks are missing")


def validate_combat(result: dict, identity: dict) -> None:
    """Bind original combat, monsters, wildlife and rewards to this isolated player."""
    require(isinstance(result, dict) and set(result) == COMBAT_FIELDS,
            "Phase 14 combat proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported combat proof schema")
    require(result.get("identity") == identity, "Combat embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Combat proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Combat detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed combat detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid combat detail check name")
        require(name not in names and check["passed"] is True,
                "Combat detail checks contain a duplicate or a failed check")
        names.add(name)
    require(COMBAT_DETAIL_CHECKS <= names, "Required combat checks are missing")


def validate_story(result: dict, identity: dict) -> None:
    """Bind original conversations, quest progress and consequences to this player."""
    require(isinstance(result, dict) and set(result) == STORY_FIELDS,
            "Phase 15 story proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported story proof schema")
    require(result.get("identity") == identity, "Story embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Story proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Story detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed story detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid story detail check name")
        require(name not in names and check["passed"] is True,
                "Story detail checks contain a duplicate or a failed check")
        names.add(name)
    require(STORY_DETAIL_CHECKS <= names, "Required story checks are missing")


def validate_residents(result: dict, identity: dict) -> None:
    """Bind original routines, roaming and social consequences to this player."""
    require(bool(RESIDENTS_DETAIL_CHECKS), "Resident callback contract is not frozen")
    require(isinstance(result, dict) and set(result) == RESIDENTS_FIELDS,
            "Phase 16 residents proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported residents proof schema")
    require(result.get("identity") == identity, "Residents embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Residents proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Residents detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed residents detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid residents detail check name")
        require(name not in names and check["passed"] is True,
                "Residents detail checks contain a duplicate or a failed check")
        names.add(name)
    require(RESIDENTS_DETAIL_CHECKS <= names, "Required residents checks are missing")


def validate_professions(result: dict, identity: dict) -> None:
    """Bind original professions, recipes, shops and fishing to this player."""
    require(bool(PROFESSIONS_DETAIL_CHECKS), "Professions callback contract is not frozen")
    require(isinstance(result, dict) and set(result) == PROFESSIONS_FIELDS,
            "Phase 17 professions proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported professions proof schema")
    require(result.get("identity") == identity, "Professions embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Professions proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Professions detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed professions detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid professions detail check name")
        require(name not in names and check["passed"] is True,
                "Professions detail checks contain a duplicate or a failed check")
        names.add(name)
    require(PROFESSIONS_DETAIL_CHECKS <= names, "Required professions checks are missing")


def validate_home(result: dict, identity: dict) -> None:
    """Bind the original house and yard designers to this player."""
    require(bool(HOME_DETAIL_CHECKS), "Home callback contract is not frozen")
    require(isinstance(result, dict) and set(result) == HOME_FIELDS,
            "Phase 18 home proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported home proof schema")
    require(result.get("identity") == identity, "Home embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Home proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Home detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed home detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid home detail check name")
        require(name not in names and check["passed"] is True,
                "Home detail checks contain a duplicate or a failed check")
        names.add(name)
    require(HOME_DETAIL_CHECKS <= names, "Required home checks are missing")


def validate_farm(result: dict, identity: dict) -> None:
    """Bind the original garden, production stations and water types to this player."""
    require(bool(FARM_DETAIL_CHECKS), "Farm callback contract is not frozen")
    require(isinstance(result, dict) and set(result) == FARM_FIELDS,
            "Phase 19 farm proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported farm proof schema")
    require(result.get("identity") == identity, "Farm embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Farm proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Farm detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed farm detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid farm detail check name")
        require(name not in names and check["passed"] is True,
                "Farm detail checks contain a duplicate or a failed check")
        names.add(name)
    require(FARM_DETAIL_CHECKS <= names, "Required farm checks are missing")


def validate_areas(result: dict, identity: dict) -> None:
    """Bind the original special areas and challenges to this player."""
    require(bool(AREAS_DETAIL_CHECKS), "Areas callback contract is not frozen")
    require(isinstance(result, dict) and set(result) == AREAS_FIELDS,
            "Phase 20 areas proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported areas proof schema")
    require(result.get("identity") == identity, "Areas embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Areas proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Areas detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed areas detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid areas detail check name")
        require(name not in names and check["passed"] is True,
                "Areas detail checks contain a duplicate or a failed check")
        names.add(name)
    require(AREAS_DETAIL_CHECKS <= names, "Required areas checks are missing")


def validate_atmosphere(result: dict, identity: dict) -> None:
    """Bind the hour, weather, lamps, atlas, travel, achievements and settings to this player."""
    require(bool(ATMOSPHERE_DETAIL_CHECKS), "Atmosphere callback contract is not frozen")
    require(isinstance(result, dict) and set(result) == ATMOSPHERE_FIELDS,
            "Phase 21 atmosphere proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported atmosphere proof schema")
    require(result.get("identity") == identity, "Atmosphere embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Atmosphere proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Atmosphere detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed atmosphere detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid atmosphere detail check name")
        require(name not in names and check["passed"] is True,
                "Atmosphere detail checks contain a duplicate or a failed check")
        names.add(name)
    require(ATMOSPHERE_DETAIL_CHECKS <= names, "Required atmosphere checks are missing")


def validate_completion(result: dict, identity: dict) -> None:
    """Bind the ending, New Game+, the return to Godot, frame times and the long session to this player."""
    require(bool(COMPLETION_DETAIL_CHECKS), "Completion callback contract is not frozen")
    require(isinstance(result, dict) and set(result) == COMPLETION_FIELDS,
            "Phase 22 completion proof has missing or unexpected fields")
    require(type(result.get("schemaVersion")) is int and result["schemaVersion"] == 1,
            "Unsupported completion proof schema")
    require(result.get("identity") == identity, "Completion embedded identity differs from package identity")
    require(result.get("success") is True and result.get("gameSaveAccessed") is False,
            "Completion proof failed or accessed existing game saves")
    checks = result.get("checks")
    require(isinstance(checks, list) and bool(checks), "Completion detail checks are missing")
    names = set()
    for check in checks:
        require(isinstance(check, dict) and set(check) == {"name", "passed"}, "Malformed completion detail check")
        name = check["name"]
        require(isinstance(name, str) and re.fullmatch(r"[a-z0-9_]{1,80}", name) is not None,
                "Invalid completion detail check name")
        require(name not in names and check["passed"] is True,
                "Completion detail checks contain a duplicate or a failed check")
        names.add(name)
    require(COMPLETION_DETAIL_CHECKS <= names, "Required completion checks are missing")
    if identity["phase"] >= 23:
        require(FINISH_DETAIL_CHECKS <= names, "Required title, intro and hearts check is missing")
    if identity["phase"] >= 24:
        require(EXPANSION_DETAIL_CHECKS <= names, "Required content layer, water and identity checks are missing")
    if identity["phase"] >= 25:
        require(FEEL_DETAIL_CHECKS <= names, "Required sparks, camera and rumble check is missing")
    if identity["phase"] >= 26:
        require(LIVING_DETAIL_CHECKS <= names, "Required living world check is missing")
    if identity["phase"] >= 27:
        require(SETTINGS_DETAIL_CHECKS <= names, "Required settings screen check is missing")
    if identity["phase"] >= 28:
        require(STORY_LAYER_DETAIL_CHECKS <= names, "Required story layer check is missing")
    if identity["phase"] >= 29:
        require(STYLE_DETAIL_CHECKS <= names, "Required look and outline check is missing")
    if identity["phase"] >= 30:
        require(PIXEL_DETAIL_CHECKS <= names, "Required pixel picture check is missing")
    if identity["phase"] >= 31:
        require(TERRAIN_DETAIL_CHECKS <= names, "Required pixel terrain check is missing")
    if identity["phase"] >= 32:
        require(OBJECT_DETAIL_CHECKS <= names, "Required pixel objects check is missing")
    if identity["phase"] >= 33:
        require(LOOSE_DETAIL_CHECKS <= names, "Required pixel loose drawings check is missing")
    if identity["phase"] >= 34:
        require(HERO_DETAIL_CHECKS <= names, "Required pixel hero check is missing")
    if identity["phase"] >= 35:
        require(PEOPLE_DETAIL_CHECKS <= names, "Required pixel villagers check is missing")
    if identity["phase"] >= 36:
        require(FOES_DETAIL_CHECKS <= names, "Required pixel creatures check is missing")
    maps, average, slowest = result["frameMaps"], result["frameAverageMs"], result["frameSlowestMs"]
    require(isinstance(maps, list) and len(maps) == 5 and len(set(maps)) == 5 and all(isinstance(name, str) for name in maps),
            "Frame times must cover five different maps")
    for values in (average, slowest):
        require(isinstance(values, list) and len(values) == len(maps) and all(type(value) in (int, float) and value > 0 for value in values),
                "Frame times are missing")
    require(all(value <= COMPLETION_FRAME_BUDGET_MS for value in average), "Average frame time exceeds the budget")
    require(result["sessionMaps"] == 37 and result["sessionErrors"] == 0 and type(result["sessionSimulatedMinutes"]) in (int, float)
            and result["sessionSimulatedMinutes"] >= 11.5 and type(result["sessionMemoryGrowthMb"]) in (int, float)
            and result["sessionMemoryGrowthMb"] < 200, "The long session is incomplete, had errors or kept growing")


def _validate_runtime_inputs(receipt: dict, payload: dict[str, bytes]) -> None:
    packages = receipt.get("unityPackages")
    require(isinstance(packages, list) and bool(packages), "Phase 8 resolved package identities are missing")
    packages_seen = set()
    for row in packages:
        require(isinstance(row, dict) and set(row) == {"name", "version", "source"},
                "Malformed resolved Unity package identity")
        name = row["name"]
        require(isinstance(name, str) and name not in packages_seen and
                (name.startswith("com.unity.modules.") or name == "com.unity.inputsystem") and
                isinstance(row["version"], str) and re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", row["version"]) is not None and
                row["source"] == ("registry" if name == "com.unity.inputsystem" else "builtin"),
                "Invalid or duplicate resolved Unity package identity")
        packages_seen.add(name)
    require("com.unity.inputsystem" in packages_seen, "Native Input System package identity is missing")
    rows = receipt.get("runtimeDllInputs")
    require(isinstance(rows, list) and bool(rows), "Phase 8 native runtime DLL witnesses are missing")
    seen = set()
    for row in rows:
        require(isinstance(row, dict) and set(row) == {"name", "bytes", "sha256"}, "Malformed runtime DLL witness")
        name = row["name"]
        require(isinstance(name, str) and re.fullmatch(r"[A-Za-z0-9_.-]+\.dll", name) is not None and name not in seen,
                "Unsafe or duplicate runtime DLL witness")
        seen.add(name)
        target = named("BlueMapUnityProbe_Data/Managed/", receipt["identity"]) + name
        require(target in payload and type(row["bytes"]) is int and row["bytes"] == len(payload[target]) and
                isinstance(row["sha256"], str) and re.fullmatch(r"[0-9a-f]{64}", row["sha256"]) is not None and
                row["sha256"] == hashlib.sha256(payload[target]).hexdigest(),
                "Packaged runtime DLL differs from its build source witness")
    require("Unity.InputSystem.dll" in seen, "Native Input System DLL witness is missing")


def _validate_pe(raw: bytes, name: str) -> None:
    require(len(raw) >= 64 and raw[:2] == b"MZ", f"Runtime binary is not PE: {name}")
    offset = struct.unpack_from("<I", raw, 0x3C)[0]
    require(64 <= offset <= 1024 * 1024 and offset + 26 <= len(raw),
            f"Runtime binary has an invalid PE offset: {name}")
    require(raw[offset:offset + 4] == b"PE\0\0" and
            struct.unpack_from("<H", raw, offset + 4)[0] == 0x8664 and
            struct.unpack_from("<H", raw, offset + 24)[0] == 0x20B,
            f"Runtime binary is not Windows x64 PE32+: {name}")


def _instructions(identity: dict) -> bytes:
    description = {
        3: "Migratiefase 3: deze kleine controlebuild is nog niet de overgezette game.\n",
        6: "Migratiefase 6: originele beelden, animaties, audio en teksten; nog niet de overgezette game.\n",
        7: "Migratiefase 7: technische spelbasis en originele presentatie; nog niet de overgezette game.\n",
        8: "Migratiefase 8: speler, camera en bediening; nog niet de volledige overgezette game.\n",
        9: "Migratiefase 9: veilige opslag en import van saves en instellingen; nog niet de volledige overgezette game.\n",
        10: "Migratiefase 10: eerste speelbare route tussen dorp, woning en bos; nog niet de volledige overgezette game.\n",
        11: "Migratiefase 11: alle 37 gebieden, interieurs en toegangspunten; nog niet de volledige overgezette game.\n",
        12: "Migratiefase 12: oorspronkelijke inventaris, buit en woning- en kustopslag; nog niet de volledige overgezette game.\n",
        13: "Migratiefase 13: oorspronkelijke ervaring, statistieken, uitrusting, upgrades en uiterlijk; nog niet de volledige overgezette game.\n",
        14: "Migratiefase 14: oorspronkelijke gevechten, monsters, wilde dieren, projectielen en beloningen; nog niet de volledige overgezette game.\n",
        15: "Migratiefase 15: oorspronkelijke gesprekken, quests, voorwaarden, beloningen en verhaalgevolgen; nog niet de volledige overgezette game.\n",
        16: "Migratiefase 16: bewegende bewoners, dagroutines, wereldherinneringen en de gezamenlijke maaltijd; nog niet de volledige overgezette game.\n",
        17: "Migratiefase 17: de zeven beroepen, vindplaatsen, gereedschap, recepten, werkplaatsen, winkels en vissen; nog niet de volledige overgezette game.\n",
        18: "Migratiefase 18: je eigen huis en erf inrichten met meubels, vloer, wand en licht, paden, hekken, poortjes en bouwruimte; nog niet de volledige overgezette game.\n",
        19: "Migratiefase 19: je eigen tuin met kanalen, gewassen, boomgaard, mesthoop, wijnvaten en bijenkast, en benoemde watertypes; nog niet de volledige overgezette game.\n",
        20: "Migratiefase 20: bijzondere gebieden en uitdagingen: sluizen, spiegels, vuurkorven, woestijn en bergpas, archief, resonantieproef, arena, kustavonturen en schietbaan; nog niet de volledige overgezette game.\n",
        21: "Migratiefase 21: het uur van de dag, donkere grotten, weer, lamplicht en achtergrondgeluid, de wereldkaart (N), snelreizen tussen altaren, prestaties (T), het beestenboek (B) en taal en geluid in het pauzemenu; nog niet de volledige overgezette game.\n",
        22: "Migratiefase 22: het einde met epiloog en aftiteling, Nieuw spel+, een veilige kopie terug naar de Godot-game, gemeten beeldtijden en een lange speelsessie door alle 37 gebieden. Unity is nog niet de hoofdversie; dat is de laatste fase.\n",
        23: "Fase 23: Unity is de hoofdversie. De game begint met een titelscherm (Doorgaan, Nieuw spel, Nieuw spel+, geluid, bediening, opslag en import) en de openingspagina's, en toont je levens als hartjes. Nog niet alles uit de Godot-game is overgezet; zie de pagina van fase 23 op GitHub.\n",
        79: "Versie 0.75: alles in stijl 2. De laatste originele tekeningen (dorpsgrond, huizen en kamers, tuin en erf, bewoners, avondeten, kust en waterval) zijn opnieuw getekend, en de warme look en de omlijning staan altijd aan.",
        78: "Versie 0.74: sneller en met laadschermen. Opstarten, Nieuw spel en Doorgaan tonen een laadscherm met een voortgangsbalk, reizen gaat met een korte overgang, en opslaan gebeurt op de achtergrond zodat de game niet meer vastloopt.",
        77: "Versie 0.73: de hele UI in stijl 2. Het menu, alle vensters, knoppen, dialogen, de rugzak, de kaart, de winkel, het titelscherm en de HUD zijn opnieuw getekend in hout en perkament, met een eigen pixellettertype dat even scherp is als de wereld.",
        76: "Versie 0.72: de nieuwe look is nu gewoon de game. De schakelaar Nieuwe look bij Instellingen is weg: de hele wereld, alle figuren, voorwerpen, projectielen, wapens en iconen staan altijd in stijl 2, met 32 pixels per tegel in hele veelvouden op elk scherm; een eerder opgeslagen keuze voor de oude look wordt niet meer gebruikt.",
        75: "Versie 0.71: de rest van de wereld in stijl 2. De tempel, de arena, de dieptes, de getijdenholte, alle kamers en huizen, het meer, het Dauwbos en de mistige tuin zijn opnieuw getekend, net als alle overige losse tekeningen (bijenkorven, vaten, boomgaard, bewoners met hun spullen, de grote decorstukken), de pijlen en andere projectielen, de zwaarden en de boog in de hand en alle iconen van voorwerpen, op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven.",
        74: "Versie 0.70: de kluis en de ruïnes in stijl 2. De vloer, de muren, de scheuren en de zuilen van De Vergeten Ruïne en de kluis onder het moeras zijn opnieuw getekend, net als de boekenkasten, de drie platen, de schietschijf, de gedenksteen, het dagboek en het reliëf, op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven.",
        73: "Versie 0.69: het moeras in stijl 2. Het moeraswater, de modder, de sprieten, het riet en de treurwilgen zijn opnieuw getekend, net als het kompas, de boeken op hun lessenaars, de koperen wielen, de visplek en de moerasplanten van het Kruipmoeras, op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven; keien en dode bomen op de modder staan nu op modder in plaats van op een vierkantje gras.",
        72: "Versie 0.68: de woestijn in stijl 2. Het woestijnzand, de zandsteen, de sprieten en de cactussen zijn opnieuw getekend, net als de zonnebron, de waterpomp en de woestijnplanten van de Dorstvallei en de Zonnebron, op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven.",
        71: "Versie 0.67: de sneeuw in stijl 2. De sneeuw, het ijs, de dennen, de besneeuwde struiken en keien, de rotswanden en trappen van de stoompiek zijn opnieuw getekend, net als de lantaarns, de vuurkorven, de tenten, de klimpalen en alle bergplanten van het ijsdal, de bergpas en de stoompiek, op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven.",
        70: "Versie 0.66: de grot in stijl 2. De grotvloer, de rotswanden, de kristallen en stalagmieten zijn opnieuw getekend, net als de lichtstraalpuzzel van de prismamijn, de kristalsokkels, de echokristallen, de kist, de fakkel, het erts en de grotvoorwerpen, op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven.",
        69: "Versie 0.65: de kust in stijl 2. De zee, het ondiepe water, het strand, de duinen, de kliffen en de vlonders zijn opnieuw getekend, net als de vuurtorens, het havenhuis, de steigers met bootjes, de getijdenposten, de planten, schelpen en het drijfhout om te verzamelen en de borden, op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven.",
        68: "Versie 0.64: het bos in stijl 2. De waterval, de planten en struiken om te plukken, de bessen, paddenstoelen, takken, stenen, het erts, de stronk, de kist, de poorten, de schietschijf, de vlag, de sporen en de ruïnemuur, trap en grotingang zijn opnieuw getekend op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven.",
        67: "Versie 0.63: de dieren en vijanden in stijl 2. Alle 35 wezens (slijmen, vleermuis, hazen, vossen, meeuw, motten, kat, kikker, slang, spuwer, magier, skeletten, de wezens van de gebieden, golems, de koning en de bewaker) zijn opnieuw gemaakt in Blender zoals de held, met vijf harde tinten per materiaal en licht van linksboven, op 32 pixels per tegel.",
        66: "Versie 0.62: de bewoners in stijl 2. Alle 35 dorpelingen zijn gebouwd met het 3D-model van de held in Blender, elk met eigen kleren, haar, baarden, hoeden, kappen, schorten en dingen in de hand (staf, speer, lantaarn, boek, schep); 4 beelden staan en 8 lopen in drie richtingen, 32 pixels per tegel.",
        65: "Versie 0.61: het dorp in stijl 2. De grond (gras, paden, water, bloemen en plukjes), de huizen met daken, muren, ramen en deuren, de bomen, struiken, stenen, hekken, de put, kisten en bruggen, de gebouwen langs het plein (tempelpoort, gilde, herberg, smederij en winkel), de lantaarns, borden, de fontein en de bewaarsteen zijn opnieuw getekend op 32 pixels per tegel, met vijf harde tinten per materiaal en licht van linksboven. Gras, paden, water en bomen zijn in andere gebieden ook nieuw.",
        64: "Versie 0.60: het begin van stijl 2. Het beeld is ongeveer 640 bij 360 getekende pixels, 32 per tegel, zo fijn als de originele tekeningen. De held is helemaal opnieuw getekend vanuit een 3D-model in Blender: met ogen, handen en schaduw van linksboven, in alle kleren, dertien kapsels en vier hoeden. De rest van de wereld volgt in de volgende versies.",
        63: "Versie 0.59: de iconen van voorwerpen in de nieuwe look. Alle 227 iconen van het origineel zijn overgenomen in de kleuren van het palet en twee keer zo fijn (32 pixels). De tas, het personagescherm en een voorwerp op de grond tonen ze zolang de nieuwe look aan staat. Het zijn de oude tekeningen in een nieuw jasje, geen nieuwe tekeningen.",
        62: "Versie 0.58: meer kapsels en kleding voor de held in de nieuwe look. De held wordt nu uit drie lagen gelegd: een lijf zonder haar, het haar en de hoed. Er zijn dertien kapsels (kaal, gemillimeterd, kort, kuif, stekels, hanenkam, krullen, bob, lang, staart, knot, vlecht en twee staartjes); elk van de 90 kapsels van het origineel toont er een van. Een rok en een korte broek zijn nu te zien. Onder een hoed verdwijnt het haar boven de rand.",
        61: "Versie 0.57: wat door de lucht vliegt, in de nieuwe look. De pijl van de held, de pijl van een vijand, de scherf van de wachter en de doorn zijn in 24 richtingen getekend, de steen in 8 standen van zijn tuimeling; de slijmbal en de bol veranderen alleen van vorm. Geen plaatje wordt nog gedraaid en een projectiel dat vervaagt dooft.",
        60: "Versie 0.56: de effecten in de nieuwe look. Alle lijnen die het spel glad tekende (waarschuwingen van vijanden, ringen, banen, de lijnen van de technieken van de held en de sporen van pijlen) worden nu op het pixelraster geschilderd in kleuren van het palet. Een vage lijn wordt een dambord in plaats van doorschijnend. Vonken en schokgolven vallen op het raster en nemen een paletkleur.",
        59: "Versie 0.55: de arm van de held mikt mee. De plaatjes van zwaard en boog bevatten nu de hele arm, gezien vanaf de schouder; de held zelf toont bij een slag of schot alleen een mouw. De arm wijst daardoor waar de speler mikt. Ook de boog zit nu in de hand, en de held neemt bij het schieten zijn slaghouding aan.",
        58: "Versie 0.54: het zwaard zit in de hand van de held. Elk zwaardplaatje heeft een vuist om het gevest; de game legt die vuist op de hand van de geheven arm, zodat het zwaard vanuit de hand zwaait en niet meer vanuit het midden van het lijf.",
        57: "Versie 0.53: wat de held in de hand heeft, in de nieuwe look. De vier zwaarden (hout, ijzer, kristal, ster) met hun zwaai en de bredere zwaai van de combo, en de boog met zijn pees. Elk is in 24 richtingen getekend, zodat geen plaatje gedraaid wordt en elke pixel recht blijft.",
        56: "Versie 0.52: de held draagt in de nieuwe look wat de speler heeft aangetrokken. Hoed, kapsel (kort of lang), jurk, mantel, rugzak en sjaal veranderen de vorm; tuniek, broek, haar, mantel, sjaal en hoed krijgen de gekozen kleur, gezocht in het palet. Wie niets draagt houdt het eigen reispak van de held.",
        55: "Versie 0.51: de dampkroon en de zonnekloof zonder hun grote oude tekening. De nieuwe grond van beide kaarten lag al klaar onder een oud plaatje; dat is nu weg. Op de dampkroon toont de rots onder elk terras een wand van twee tegels hoog met sneeuw op de rand, en waar het pad door de rots klimt liggen trappen. In de zonnekloof zijn de muren nu de nieuwe zandsteen; de zonneschermen met hun schaduw zijn uit het oude plaatje gesneden en omgekleurd.",
        54: "Versie 0.50: de laatste oude resten. Het publiek van de arena bestaat nu uit 141 dorpelingen in de nieuwe stijl. Vijftien andere tekeningen (het scorebord, de gebouwen bij het meer, de iglo, het bord van het moeras, de stenen rond twee bronnen, de waterwerken van het moeras en de kampen van de woestijn) zijn het origineel, verdubbeld met gladdere randen en omgekleurd naar het palet; paars is blauw geworden.",
        53: "Versie 0.49: oude resten in de nieuwe look. 16 staande figuren (de bewoners van de herinneringen, de visser en de gasten van de vissersmaaltijd, de twee havenbewoners) zijn nu dorpelingen in de nieuwe stijl, met wat ze vasthouden. In het dorp zijn de composthoop, de wijnvaten, de bijenkast, de roosters en de wielen van de opening, de boomgaardbomen, de margrieten en het hek nieuw; verder de vlag bij de ingang van het oefenterrein, het kleed van de vissersmaaltijd en de waarschuwingsring van de koning.",
        52: "Versie 0.48: het dauwbos, de misttuin, de wachthof en het meer in de nieuwe look. Het meer heeft een strand van zand dat grillig in het gras en het water overgaat, met riet, meerpalen en waterlelies in het water. 23 losse tekeningen zijn nieuw: de planten om te plukken, de runenstenen van het dauwbos, de dauwklauw, het net, de mand en het bord van de vissersmaaltijd, de visplek en het wapenrek van de wachthof.",
        51: "Versie 0.47: de kamers in de nieuwe look: de herberg, de winkel, de smederij, de bibliotheek, je huis, de vissershut en de werkplaats aan de kust. De muur is van donker hout met een voorkant van planken en werpt schaduw op de vloer. Tegen de muur staan boekenkasten, de bibliotheek heeft parket en een groen kleed, en er liggen matten, bedden en toonbanken. 24 losse tekeningen zijn nieuw, van het fornuis en de gedekte tafel tot de werkbank, de lessenaar en de smeedsteen.",
        50: "Versie 0.46: de getijdenholte in de nieuwe look. De vloer is van natte platen met plassen en mos in de voegen, de zeemuur is donker met een voorkant waar wier langs de voet groeit, en de muur werpt schaduw op de vloer. Het water ligt lager dan de steen: onder een vloer zie je de rand van de kade, en tegen de muur staat schuim.",
        49: "Versie 0.45: de dieptes in de nieuwe look. De vloer is van donkere platen, de muur is bijna zwart met een blauwe voorkant en werpt schaduw op de vloer. De runenplaten gloeien blauw in de vloer en de kristallen zijn hoger dan een tegel: je loopt erachter langs. Ook de echozaal in de grot heeft deze vloer. Vijf losse tekeningen zijn nieuw: het hek van de dieptes, de kristallamp, de wachter, zijn zuil en de plek van de echoproef. Wat paars was is diepblauw geworden.",
        48: "Versie 0.44: de arena en de arenahal in de nieuwe look. In de ring ligt geharkt zand tussen grijze muren met een voorkant en schaduw; de tribune heeft stenen banken, de poorten hebben ijzeren tralies en de doorgang is een open boog. De hal heeft een vloer van planken, de rode loper, een houten toonbank en kratten op de planken. Vijf losse tekeningen zijn nieuw: de gong, het vaandel, het wapenrek en de prijzenplank (leeg en gevuld). Het publiek en het scorebord zijn nog oud, net als de arena in het dorp van buiten.",
        47: "Versie 0.43: de tempel van binnen in de nieuwe look. De vloer is een dambord van gepolijste lichte tegels, de muur is donker metselwerk met een voorkant en schaduw op de vloer. De rode loper heeft een gouden rand, de runen gloeien blauw in de vloer in vier vormen, en de trap naar beneden en de deur zijn opnieuw getekend. Drie losse tekeningen zijn nieuw: de fakkel, het zegel naar de dieptes en het ijzeren hek. De tempel in het dorp, van buiten gezien, is niet veranderd.",
        46: "Versie 0.42: de rietkluis en de ruines in de nieuwe look. De vloer is van lichte tegels met mos in de voegen, de muur is donker metselwerk; waar vloer onder een muur ligt zie je de voorkant van de muur met een lichte rand, en de muur werpt schaduw op de vloer. De zuil is hoger dan een tegel en je loopt erachter langs; gebarsten tegels en de trap zijn opnieuw getekend. Negen losse tekeningen zijn nieuw: de drie tekeningen in de rietkluis, de boekenkast, de gedenksteen (gebarsten en hersteld), het relief, het dagboek en de schietschijf. Het water in de rietkluis heeft nog een rechte rand.",
        45: "Versie 0.41: het moeras in de nieuwe look. Het Kruipmoeras heeft nieuwe grond: donker moeraswater met kroos en natte modder met plassen; het water heeft een donkere oever en een rand van kroos. Pollen, riet en de wilg zijn opnieuw getekend; het riet is hoger dan een tegel en je loopt erachter langs, de wilg is een hele nieuwe boom met hangende takken. Twaalf losse tekeningen zijn nieuw: de lier, het sluiswiel, de tentoonstellingstafels, de wilgenstronk, de visplek en wat je in het moeras verzamelt. De oude waterlaag is nog oud.",
        44: "Versie 0.40: de woestijn in de nieuwe look. De Dorstvallei en de Zonnekloof hebben nieuwe grond: kaal woestijnzand met lange ribbels en zandsteen in lagen; het zandsteen loopt met een rafelige, beschaduwde rand in het zand over. Droge pollen en de cactus zijn opnieuw getekend; de cactus is nu hoger dan een tegel en je loopt erachter langs. Dode bomen staan er op zand in plaats van op gras, en de oase heeft het nieuwe gras en water. Negen losse tekeningen zijn nieuw: de waterpomp, de bron in de Zonnekloof (droog en stromend), het zandsteenblok en wat je in de woestijn verzamelt. De bewoner en de oude waterlaag zijn nog oud.",
        43: "Versie 0.39: de sneeuw in de nieuwe look. Het IJsdal, de Bergpas en de Dampkroon hebben nieuwe grond: sneeuw met zachte, blauw beschaduwde richels en ijs met glans en barsten; de sneeuw loopt met een rafelige rand over het pad en het ijs. Droge pollen, besneeuwde struiken en rotsen en de den zijn opnieuw getekend; rotsen, de put en kratten staan er op sneeuw in plaats van op gras. 33 losse tekeningen zijn nieuw: de lantaarn, de vuurkorven, de touwankers en het kamp op de pas, de routekaart en alles wat je in de sneeuw verzamelt. De daken hebben nog geen sneeuw en de vier bewoners en de waterlaag zijn nog oud.",
        42: "Versie 0.38: de grot en de mijn in de nieuwe look. De grotvloer en de rots eromheen zijn opnieuw getekend; de rots loopt met een rafelige, beschaduwde rand in de vloer over in plaats van langs het raster. Kristallen en stalagmieten staan als nieuwe tekeningen op de vloer. Vijftien losse tekeningen zijn nieuw: de open kist, de echokristallen, het mededelingenbord, de kern van de mijn, ijzererts, de stenen kommen en de fakkel; de vijf spiegels met hun lichtstraal zijn de oorspronkelijke tekeningen in de nieuwe kleuren. De mijnwerker en de waterlaag in de mijn zijn nog oud.",
        41: "Versie 0.37: de voorwerpen van de kust in de nieuwe look. Op de zes kustkaarten en in de getijdenholte zijn 47 losse tekeningen opnieuw getekend: de zeilboten aan hun meerring, de vuurtoren, de nettenschuur, het havenkantoor, de deur van de werkplaats, de zeekaarten, de getijdenstations (bolder met touw, peilschaal, kist), het waterrad, de sluis, de rustende wachter, het afdak, de bank, de logboeken en alle planten, noten, bloemen en vondsten die je aan de kust kunt verzamelen. De twee bewoners van de haven en de stenen vloer van de getijdenholte zijn nog oud.",
        40: "Versie 0.36: de grond van de kust in de nieuwe look. Zee, ondiep water, strand, duin, klif en steiger zijn opnieuw getekend op de zes kustkaarten (kust, haven, landtong, riviermonding, meeuweneiland en getijdenbaai), met branding waar het water het land raakt en rafelige overgangen tussen alle soorten grond. De grondlaag kent nu acht soorten grond in plaats van drie. Voorwerpen en gebouwen aan de kust en de getijdenholte zijn nog oud.",
        39: "Versie 0.35: het bos in de nieuwe look. In het bos en aan de bosrand zijn 27 losse tekeningen opnieuw getekend: kruiden, vingerhoedskruid, grasklokjes, zaden, wortels, hazelaar, bosbes, framboos, braam, wilde appel, kastanje, walnoot, wilde druif, paddenstoelen, takken, stenen, koperrots, berkenstronk, kist, de twee hekken, de schietschijf, de vlag van het oefenterrein, de sporen en de waterval. De ruïnemuur, de trap van de ruïne en de grotingang zijn nieuwe tegels. Buiten het bos en het dorp zijn grond en voorwerpen nog oud.",
        38: "Versie 0.34: alle dieren en vijanden in de nieuwe look. De laatste 18 zijn opnieuw getekend: de luisteraar, de braamstruik, de sluiper, de wachter, de zanger, de sneeuwmakaak, de kristalkever, de huidmot, de wortelstronk, de slingeraar, de ram, de krab, het dwaallicht, de hoeder, de golem, de leegtegolem, de slijmkoning en de wachter van de diepte. Alle 35 bladen hebben nu een nieuwe tekening. De grote vijanden zijn dezelfde tekencode met meer pixels, dus ze hebben grovere vormen en minder detail dan hun grootte toelaat. Paars bestaat niet in het vaste palet: de leegtegolem is blauw en de wachter grijs met blauwe kristallen. Een aantal is een andere vijand in andere kleuren (sluiper is de vos, huidmot de mot, hoeder de krab, leegtegolem en wachter de golem).",
        37: "Versie 0.33: acht dieren en vijanden erbij in de nieuwe look. Met de Nieuwe look aan zijn nu ook de zandhaas, de woestijnvos, de moerasvors, de waterslang, de slijmspuwer, de magier, de prismamot en het skelet met boog opnieuw getekend; samen met versie 0.32 zijn dat 17 van de 35. Het skelet kijkt vier kanten op en spant zijn boog. De andere 18, waaronder de golems en alle eindbazen, zijn nog de oude tekeningen. Paars bestaat niet in het vaste palet: de magier en de prismamot zijn blauw. Het skelet dat naar links kijkt is het gespiegelde beeld van rechts, dus daar valt het licht van de verkeerde kant.",
        36: "Versie 0.32: de eerste dieren en vijanden in de nieuwe look. Met de Nieuwe look aan zijn negen dieren en vijanden opnieuw getekend, met de hand zoals de held: de groene, rode en blauwe slijm, de vleermuis, de haas, de mot, de meeuw, de vos en de kat. Ze bewegen op dezelfde momenten als voorheen (rustig, geschrokken of op de vlucht) en zijn even groot. De andere 26 vijanden en dieren, waaronder alle eindbazen, zijn nog de oude tekeningen; in een gebied kunnen oud en nieuw dus naast elkaar staan. Paars bestaat niet in het vaste palet: de vleermuis is grijsblauw.",
        35: "Versie 0.31: de bewoners in de nieuwe look. Met de Nieuwe look aan zijn alle 33 bewoners met een eigen tekening en de twee dorpswerkers (tuinman en bode) opnieuw getekend, even groot als de held: van voren, van achteren en van opzij, stilstaand en lopend, met eigen kleuren, hoeden, kappen, baarden, lang haar, gewaden en schorten. Wat ze in de hand hielden (staf, speer, boog, lantaarn, boek) is nog niet getekend, en paars bestaat niet in het vaste palet: paarse kleren zijn blauw of roodbruin. Dieren, vijanden en de figuren uit herinneringen zijn nog de oude tekeningen.",
        34: "Versie 0.30: de held in de nieuwe look. Met de Nieuwe look aan is de held opnieuw getekend: van voren, van achteren en van opzij, met eigen beelden voor stilstaan, lopen, rennen en een handeling. De fontein op het dorpsplein toont nu ook de nieuwe tekening. In de nieuwe look draagt de held nog een vast pak: gekozen haar, kleding en uitrusting zie je daar nog niet. Dorpelingen en vijanden zijn nog de oude tekeningen en daardoor kleiner dan de held.",
        33: "Versie 0.29: de nieuwe look in het dorp. Met de Nieuwe look aan zijn nu ook de smederij, de winkel, de tempelpoort, het gilde en de herberg opnieuw getekend, net als de lantaarns, de borden, de fontein en de bewaarsteen. Figuren en de overige losse voorwerpen zijn nog de oude tekeningen; die volgen. De schakelaar staat uit.",
        32: "Versie 0.28: de nieuwe look krijgt zijn voorwerpen. Met de Nieuwe look aan zijn nu ook bomen, struiken, stenen, het hek, de put, kisten, de brug, de huizen en de tempelmuur opnieuw getekend op 64 pixels per tegel. Lantaarns, borden, de winkel en de figuren zijn nog de oude tekeningen; die volgen. De schakelaar staat uit.",
        31: "Versie 0.27: de nieuwe look krijgt zijn grond. Zet je bij Instellingen de Nieuwe look aan, dan zijn gras, pad en water opnieuw getekend op 64 pixels per tegel, met rafelige overgangen in plaats van rechte naden. Huizen, voorwerpen en figuren zijn nog de oude tekeningen; die volgen. De schakelaar staat uit.",
        30: "Versie 0.26: de basis voor de nieuwe pixel-art look. Bij Instellingen staat een schakelaar Nieuwe look (in opbouw); die staat uit. Zet je hem aan, dan is elke getekende pixel precies een heel aantal schermpixels groot, ook op volledig scherm. De nieuwe tekeningen zelf komen in de volgende versies. Nog niet alles uit de Godot-game is overgezet; zie de pagina van fase 23 op GitHub.\n",
        29: "Versie 0.25: de nieuwe stijl: warm licht met koele schaduwen, een zachte gloed en donkerdere hoeken, en een dunne lijn om de speler, bewoners en vijanden. Beide zijn uit te zetten bij Instellingen. Nog niet alles uit de Godot-game is overgezet; zie de pagina van fase 23 op GitHub.\n",
        28: "Versie 0.24: de Unity-game kan nu ook eigen gesprekken, opdrachten en extra praatjes voor bestaande bewoners dragen, bovenop de oorspronkelijke inhoud. Er is nog geen nieuw verhaal toegevoegd. Nog niet alles uit de Godot-game is overgezet; zie de pagina van fase 23 op GitHub.\n",
        27: "Versie 0.23: een instellingenscherm in het pauzemenu en op het titelscherm, met taal, volume, volledig scherm en schakelaars voor trilling, camera, vonken, de levende wereld en bewegend water. Nog niet alles uit de Godot-game is overgezet; zie de pagina van fase 23 op GitHub.\n",
        26: "Versie 0.22: de wereld leeft: vuurvliegjes in het donker, vlinders overdag, vallende bladeren in het bos, voetsporen in sneeuw en zand en af en toe een vis die uit het meer springt. Nog niet alles uit de Godot-game is overgezet; zie de pagina van fase 23 op GitHub.\n",
        25: "Versie 0.21: rake klappen geven vonken en een schokgolf, de camera kijkt een stukje vooruit in je looprichting en een controller trilt kort bij klappen. Nog niet alles uit de Godot-game is overgezet; zie de pagina van fase 23 op GitHub.\n",
        24: "Versie 0.20: het programma heet nu BlueMapQuest.exe, het water beweegt (glinsteringen op het meer, stroming, stoom en de geiser) en de game kan eigen Unity-inhoud dragen bovenop de oorspronkelijke catalogi. Nog niet alles uit de Godot-game is overgezet; zie de pagina van fase 23 op GitHub.\n",
    }
    controls = (
        "9: veilige opslag, import en instellingen; 8: loopwereld.\n"
        "Bronbestanden worden uitsluitend gelezen nadat je ze zelf kiest.\n"
        "De automatische controle gebruikt alleen eigen testbestanden.\n"
        "De Unity-proef bewaart gegevens apart van de bestaande Godot-game.\n"
        if identity["phase"] >= 9 else ""
    ) + (
        "De proef start in de loopwereld (pagina 8).\n"
        "WASD / pijlen: lopen; Ctrl vasthouden: rennen; Shift / K: rollen; muis: richten.\n"
        "Controller: linkerstick lopen; L3 vasthouden rennen; B rollen; rechterstick richten.\n"
        "P / Esc / Start: pauze; F1 dorp; F2 bos; F3 grot (gebiedskeuze voor deze proef).\n"
        "F9: bediening aanpassen in het geheugen van deze proef; nog geen instellingenopslag.\n"
        "1-6: oorspronkelijke presentatie; 7: spelbasis; 8: loopwereld.\n"
        "Buiten de loopwereld sluit Esc de proef.\n"
        "Omrande objectvoeten tonen botsingsruimte van nog niet volledig overgezette objecten.\n"
        if identity["phase"] >= 8 else
        ("WASD / pijlen: verplaatsen; Esc: sluiten.\n" if identity["phase"] == 3 else
         "1-6: galerijpagina; M: muziek; N: muziek stoppen; Spatie: geluid; Esc: sluiten.\n"))
    if identity["phase"] >= 9:
        controls = controls.replace("De proef start in de loopwereld (pagina 8).\n",
                                    "De proef start bij Opslag en instellingen (pagina 9).\n")
        controls = controls.replace(
            "F9: bediening aanpassen in het geheugen van deze proef; nog geen instellingenopslag.\n",
            "F9 / I / Tab / controller Select: bediening aanpassen.\n"
            "Gekoppeld profiel: gewijzigde bediening wordt in een nieuwe veilige revisie bewaard.\n"
            "Zonder gekoppeld profiel blijft gewijzigde bediening tijdelijk.\n")
        controls += ("Pagina 9: zelf importpad kiezen, een kopie importeren, een Unity-profiel openen,\n"
                     "de vorige revisie herstellen en taal/geluid instellen.\n"
                     "De loopproef overschrijft nooit het geïmporteerde avontuur.\n")
    if identity["phase"] >= 10:
        controls = (
            "De proef start bij Avontuur en opslag (pagina 9).\n"
            "Start een nieuw avontuur, hervat een Unity-speelprofiel of maak een veilige speelkopie.\n"
            "De route verbindt dorp, woning, bosrand en bos via de oorspronkelijke doorgangen.\n"
            "WASD / pijlen: lopen; Ctrl vasthouden: rennen; Shift / K: rollen; muis: richten.\n"
            "Controller: linkerstick lopen; L3 vasthouden rennen; B rollen; rechterstick richten.\n"
            "E / Enter / controller A: gebruiken en praten.\n"
            "I / Tab / Select: inventaris; Q / LB: opdrachten; F9: bediening aanpassen.\n"
            "Esc / P / Start: pauzemenu met bewaren, laden en terug naar profielen; F5: snel bewaren.\n"
            "Doorgangen werken tijdens het spelen zonder gebiedskeuzetoetsen.\n"
            "1-6: oorspronkelijke presentatie; 7: spelbasis; 8: loopproef; 9: profielen (buiten een avontuur).\n"
            "De afzonderlijke loopproef bewaart geen spelvoortgang.\n"
            "Bronbestanden worden uitsluitend gelezen nadat je ze zelf kiest.\n"
            "Het oorspronkelijke importprofiel blijft bewaard naast de afzonderlijke speelkopie.\n"
            "De automatische controle gebruikt alleen eigen testbestanden.\n"
            "De Unity-proef bewaart gegevens apart van de bestaande Godot-game.\n"
        )
    if identity["phase"] >= 11:
        controls = controls.replace(
            "De route verbindt dorp, woning, bosrand en bos via de oorspronkelijke doorgangen.\n",
            "Alle 37 bestaande gebieden en interieurs gebruiken hun oorspronkelijke doorgangen en questsloten.\n"
            "Bewaren en laden behouden de bezochte gebieden en je voortgang in de afzonderlijke speelkopie.\n")
    if identity["phase"] >= 16:
        controls += ("Bewoners volgen hun oorspronkelijke routes en reageren op herstelde plekken.\n"
                     "Bij Mila's fornuis kies je een gerecht en bereid je het in drie stappen; daarna kun je delen aan tafel.\n"
                     "De keuken ondersteunt toetsenbord, muis en controller. Automatische tests starten zonder geluid.\n")
    if identity["phase"] >= 17:
        controls += ("C opent Beroepen: kies een beroep, lees wat een recept vraagt en maak het; Tab wisselt naar eten en drinken.\n"
                     "Verzamelen met E duurt even en stopt als je wegloopt; gereedschap wordt automatisch gebruikt.\n"
                     "Winkels openen vanuit het gesprek. Bij een visplek werp je uit met E; houd E ingedrukt om de zone te laten stijgen.\n")
    if identity["phase"] >= 18:
        controls += ("Bij je bed of de tuingids in je huis kies je Je huis inrichten; buiten bij de tuingids Erf inrichten.\n"
                     "Een ontwerp wordt pas bewaard met Toepassen en opslaan; annuleren verwerpt het. Poortjes openen vanzelf.\n")
    if identity["phase"] >= 19:
        controls += ("Haal bij de tuingids je gratis hak en zaden. U opent de tuinstanden; houd E vast om de tegel voor je te bewerken.\n"
                     "Graaf een kanaal vanaf de beek, bewerk grond ernaast en plant. Gewassen groeien alleen op actieve speeltijd en verdorren niet.\n"
                     "Mesthoop, wijnvaten en bijenkast werken bij de werkplek zelf; Zaden en boomgaard verkoopt zaden bij de tuingids.\n")
    return (
        "BLUEMAP QUEST - UNITY TECHNISCHE PREVIEW\n\n" +
        description[identity["phase"]] +
        "De bestaande Godot-game en het herstelpunt blijven apart beschikbaar.\n\n"
        "Pak de volledige map uit en start " + player_name(identity) + ".exe.\n"
        "Laat alle bijbehorende bestanden en de " + player_name(identity) + "_Data-map staan.\n"
        + controls +
        ("Deze proef wijzigt geen opslagbestanden van de bestaande game.\n\n" if identity["phase"] >= 9 else
           "Deze proef gebruikt geen opslagbestanden van de bestaande game.\n\n") +
        f"Preview: {identity['previewVersion']}\nBroncommit: {identity['sourceCommit']}\n"
        f"Bronvingerafdruk: {identity['inputFingerprint']}\n"
        f"Unity {EDITOR_VERSION} ({EDITOR_REVISION}), Windows x64 / Mono.\n"
        "BUILD-IDENTITY.json en RUNTIME-CHECKS.json beschrijven deze controlebuild.\n"
        + ("FOUNDATION-CHECKS.json bevat de controles van de technische spelbasis.\n" if identity["phase"] >= 7 else "") +
        ("PLAYER-CHECKS.json bevat de controles van speler, camera en bediening.\n" if identity["phase"] >= 8 else "") +
        ("PERSISTENCE-CHECKS.json bevat de controles met eigen opslag- en importtestbestanden.\n" if identity["phase"] >= 9 else "") +
        ("ROUTE-CHECKS.json bevat de controles van de eerste speelbare route.\n" if identity["phase"] >= 10 else "") +
        ("WORLD-ACCESS-CHECKS.json bevat de controles van alle gebieden en toegangspunten.\n" if identity["phase"] >= 11 else "") +
        ("INVENTORY-CHECKS.json bevat de controles van inventaris, buit en opslag.\n" if identity["phase"] >= 12 else "") +
        ("PROGRESSION-CHECKS.json bevat de controles van ervaring, uitrusting, upgrades en uiterlijk.\n" if identity["phase"] >= 13 else "") +
        ("COMBAT-CHECKS.json bevat de controles van gevechten, monsters, wilde dieren en buit.\n" if identity["phase"] >= 14 else "") +
        ("STORY-CHECKS.json bevat de controles van gesprekken, quests, keuzes en blijvende gevolgen.\n" if identity["phase"] >= 15 else "") +
        ("RESIDENTS-CHECKS.json bevat de controles van bewonersroutines, rondlopen, herinneringen en avondgasten.\n" if identity["phase"] >= 16 else "") +
        ("PROFESSIONS-CHECKS.json bevat de controles van beroepen, recepten, werkplaatsen, winkels en vissen.\n" if identity["phase"] >= 17 else "") +
        ("HOME-CHECKS.json bevat de controles van huisinrichting, erf, paden, hekken en poortjes.\n" if identity["phase"] >= 18 else "") +
        ("FARM-CHECKS.json bevat de controles van tuin, kanalen, gewassen, boomgaard, productie en watertypes.\n" if identity["phase"] >= 19 else "") +
        ("AREAS-CHECKS.json bevat de controles van sluizen, spiegels, vuurkorven, woestijn, bergpas, archief, proef, arena, kust en schietbaan.\n" if identity["phase"] >= 20 else "") +
        ("ATMOSPHERE-CHECKS.json bevat de controles van dag en nacht, weer, lamplicht, wereldkaart, snelreizen, prestaties, beestenboek en instellingen.\n" if identity["phase"] >= 21 else "") +
        ("COMPLETION-CHECKS.json bevat de controles van het einde, Nieuw spel+, de terugweg naar Godot, beeldtijden en de lange speelsessie.\n" if identity["phase"] >= 22 else "") +
        "FILES.json bevat de bestanden, groottes en SHA256-controlesommen.\n" +
        ("\n" + RESIDENTS_THIRD_PARTY_NOTICE if identity["phase"] >= 16 else "")
    ).encode("utf-8")


def package_player(player: Path, output: Path, identity: dict,
                   runtime_result: dict, foundation_result: dict | None = None,
                   player_result: dict | None = None,
                   persistence_result: dict | None = None,
                   route_result: dict | None = None,
                   world_access_result: dict | None = None,
                   inventory_result: dict | None = None,
                   progression_result: dict | None = None,
                   combat_result: dict | None = None,
                   story_result: dict | None = None,
                   residents_result: dict | None = None,
                   professions_result: dict | None = None,
                   home_result: dict | None = None,
                   farm_result: dict | None = None,
                   areas_result: dict | None = None,
                   atmosphere_result: dict | None = None,
                   completion_result: dict | None = None) -> tuple[Path, int]:
    """Package only the verified runtime payload; never include surrounding logs."""
    validate_identity(identity)
    _validate_runtime(runtime_result, identity)
    if identity["phase"] >= 7:
        validate_foundation(foundation_result, identity)
    else:
        require(foundation_result is None, "Historical preview cannot contain phase 7 foundation proof")
    if identity["phase"] >= 8:
        validate_player(player_result, identity)
    else:
        require(player_result is None, "Historical preview cannot contain phase 8 player proof")
    if identity["phase"] >= 9:
        validate_persistence(persistence_result, identity)
    else:
        require(persistence_result is None, "Historical preview cannot contain phase 9 persistence proof")
    if identity["phase"] >= 10:
        validate_route(route_result, identity)
    else:
        require(route_result is None, "Historical preview cannot contain phase 10 route proof")
    if identity["phase"] >= 11:
        validate_world_access(world_access_result, identity)
    else:
        require(world_access_result is None, "Historical preview cannot contain phase 11 world access proof")
    if identity["phase"] >= 12:
        validate_inventory(inventory_result, identity)
    else:
        require(inventory_result is None, "Historical preview cannot contain phase 12 inventory proof")
    if identity["phase"] >= 13:
        validate_progression(progression_result, identity)
    else:
        require(progression_result is None, "Historical preview cannot contain phase 13 progression proof")
    if identity["phase"] >= 14:
        validate_combat(combat_result, identity)
    else:
        require(combat_result is None, "Historical preview cannot contain phase 14 combat proof")
    if identity["phase"] >= 15:
        validate_story(story_result, identity)
    else:
        require(story_result is None, "Historical preview cannot contain phase 15 story proof")
    if identity["phase"] >= 16:
        validate_residents(residents_result, identity)
    else:
        require(residents_result is None, "Historical preview cannot contain phase 16 residents proof")
    if identity["phase"] >= 17:
        validate_professions(professions_result, identity)
    else:
        require(professions_result is None, "Historical preview cannot contain phase 17 professions proof")
    if identity["phase"] >= 18:
        validate_home(home_result, identity)
    else:
        require(home_result is None, "Historical preview cannot contain phase 18 home proof")
    if identity["phase"] >= 19:
        validate_farm(farm_result, identity)
    else:
        require(farm_result is None, "Historical preview cannot contain phase 19 farm proof")
    if identity["phase"] >= 20:
        validate_areas(areas_result, identity)
    else:
        require(areas_result is None, "Historical preview cannot contain phase 20 areas proof")
    if identity["phase"] >= 21:
        validate_atmosphere(atmosphere_result, identity)
    else:
        require(atmosphere_result is None, "Historical preview cannot contain phase 21 atmosphere proof")
    if identity["phase"] >= 22:
        validate_completion(completion_result, identity)
    else:
        require(completion_result is None, "Historical preview cannot contain phase 22 completion proof")
    player, output = Path(player), Path(output)
    require(player.is_dir() and not player.is_symlink(), "Player directory is missing or a symlink")
    require(output.is_dir(), "Package output directory must already exist")
    require(not output.resolve().is_relative_to(player.resolve()),
            "Package output cannot be inside the player directory")
    package = output / package_filename(identity)
    require(not package.exists(), "Package already exists; previous results are never replaced")
    payload = {
        "LEESMIJ.txt": _instructions(identity), "BUILD-IDENTITY.json": _json_bytes(identity),
        "RUNTIME-CHECKS.json": _json_bytes(runtime_result),
    }
    if foundation_result is not None:
        payload["FOUNDATION-CHECKS.json"] = _json_bytes(foundation_result)
    if player_result is not None:
        payload["PLAYER-CHECKS.json"] = _json_bytes(player_result)
    if persistence_result is not None:
        payload["PERSISTENCE-CHECKS.json"] = _json_bytes(persistence_result)
    if route_result is not None:
        payload["ROUTE-CHECKS.json"] = _json_bytes(route_result)
    if world_access_result is not None:
        payload["WORLD-ACCESS-CHECKS.json"] = _json_bytes(world_access_result)
    if inventory_result is not None:
        payload["INVENTORY-CHECKS.json"] = _json_bytes(inventory_result)
    if progression_result is not None:
        payload["PROGRESSION-CHECKS.json"] = _json_bytes(progression_result)
    if combat_result is not None:
        payload["COMBAT-CHECKS.json"] = _json_bytes(combat_result)
    if story_result is not None:
        payload["STORY-CHECKS.json"] = _json_bytes(story_result)
    if residents_result is not None:
        payload["RESIDENTS-CHECKS.json"] = _json_bytes(residents_result)
    if professions_result is not None:
        payload["PROFESSIONS-CHECKS.json"] = _json_bytes(professions_result)
    if home_result is not None:
        payload["HOME-CHECKS.json"] = _json_bytes(home_result)
    if farm_result is not None:
        payload["FARM-CHECKS.json"] = _json_bytes(farm_result)
    if areas_result is not None:
        payload["AREAS-CHECKS.json"] = _json_bytes(areas_result)
    if atmosphere_result is not None:
        payload["ATMOSPHERE-CHECKS.json"] = _json_bytes(atmosphere_result)
    if completion_result is not None:
        payload["COMPLETION-CHECKS.json"] = _json_bytes(completion_result)
    seen = {_safe_path(name) for name in payload}
    total = sum(map(len, payload.values()))
    for path in sorted(player.rglob("*")):
        require(not path.is_symlink(), "Player output contains a symbolic link")
        if not path.is_file():
            continue
        relative = path.relative_to(player).as_posix()
        _public_path(relative)
        key = _safe_path(relative)
        require(key not in seen, "Player contains a duplicate or reserved package metadata file")
        seen.add(key)
        size = path.stat().st_size
        require(0 < size <= MAX_FILE_BYTES, "Runtime file is empty or exceeds the package limit")
        total += size
        require(total <= MAX_TOTAL_BYTES and len(payload) + 2 <= MAX_FILES,
                "Runtime payload exceeds the package limits")
        payload[relative] = path.read_bytes()
    manifest = {name: {"sha256": hashlib.sha256(data).hexdigest(), "bytes": len(data)}
                for name, data in sorted(payload.items())}
    payload["FILES.json"] = _json_bytes(manifest)
    require(named(REQUIRED_FILES, identity) <= set(payload), "Player output is missing required Windows runtime files")
    if identity["phase"] >= 8:
        require(named(PLAYER_INPUT_DLL, identity) in payload, "Phase 8 native Input System runtime is missing")
    for name in named(PE_FILES, identity):
        _validate_pe(payload[name], name)
    try:
        app_info = payload[named("BlueMapUnityProbe_Data/app.info", identity)].decode("utf-8-sig").splitlines()
    except UnicodeError as error:
        raise PackageError("Player app.info is invalid UTF-8") from error
    require(app_info == [company_name(identity), player_name(identity)],
            "Player app.info has the wrong identity")
    with zipfile.ZipFile(package, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for name, data in sorted(payload.items()):
            info = zipfile.ZipInfo(archive_root(identity) + "/" + name, (1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            info.create_system = 3
            info.external_attr = 0o100644 << 16
            archive.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
    return package, len(payload)


def verify_package(path: Path, receipt: dict, expected_source_commit: str | None = None) -> dict:
    """Verify an archive against a trusted public receipt without extracting it."""
    path = Path(path)
    require(path.is_file() and not path.is_symlink(), "Package is missing or a symbolic link")
    require(isinstance(receipt, dict), "Expected a receipt JSON object")
    identity = receipt.get("identity")
    validate_identity(identity)
    if expected_source_commit is not None:
        require(re.fullmatch(r"[0-9a-f]{40}", expected_source_commit) is not None and
                identity["sourceCommit"] == expected_source_commit,
                "Package source does not match the expected Git commit")
    package = receipt.get("package")
    require(isinstance(package, dict) and {"file", "sha256", "bytes", "files"} <= set(package),
            "Receipt package metadata is incomplete")
    require(path.name == package_filename(identity) == package["file"],
            "Package filename does not identify the expected phase and source")
    require(type(package["bytes"]) is int and 0 < package["bytes"] <= MAX_TOTAL_BYTES and
            path.stat().st_size == package["bytes"], "Package size differs from trusted receipt")
    require(isinstance(package["sha256"], str) and
            re.fullmatch(r"[0-9a-f]{64}", package["sha256"]) is not None and
            sha256(path) == package["sha256"], "Package checksum differs from trusted receipt")
    require(type(package["files"]) is int and 0 < package["files"] <= MAX_FILES,
            "Receipt package file count is invalid")
    root = archive_root(identity)
    payload = {}
    try:
        with zipfile.ZipFile(path) as archive:
            members = archive.infolist()
            require(not archive.comment and 0 < len(members) == package["files"] <= MAX_FILES,
                    "ZIP comment, member count or trusted file count is invalid")
            total, seen = 0, set()
            for info in members:
                require(info.orig_filename == info.filename, "ZIP member contains a truncated NUL path")
                key = _safe_path(info.filename)
                require(key not in seen, "ZIP contains duplicate Windows member paths")
                seen.add(key)
                require(info.filename.startswith(root + "/"), "ZIP has an unexpected archive root")
                relative = info.filename[len(root) + 1:]
                _public_path(relative)
                mode = info.external_attr >> 16
                require(not info.is_dir() and stat.S_IFMT(mode) in {0, stat.S_IFREG},
                        "ZIP member is a directory, symlink or other special file")
                require(not (info.flag_bits & 1) and not info.comment,
                        "Encrypted or commented ZIP members are not allowed")
                require(info.compress_type in {zipfile.ZIP_STORED, zipfile.ZIP_DEFLATED},
                        "ZIP uses an unsupported compression method")
                require(0 < info.file_size <= MAX_FILE_BYTES,
                        "ZIP member is empty or exceeds its size limit")
                total += info.file_size
                require(total <= MAX_TOTAL_BYTES, "ZIP exceeds the uncompressed size limit")
                require(info.file_size <= max(1024 * 1024, info.compress_size * 1000),
                        "ZIP member exceeds the decompression ratio limit")
            # Read only after checking every member path and declared size. ZipFile
            # checks each local header and CRC as well; nothing is extracted.
            for info in members:
                payload[info.filename[len(root) + 1:]] = archive.read(info)
    except (zipfile.BadZipFile, RuntimeError, NotImplementedError, EOFError, zlib.error) as error:
        raise PackageError("ZIP structure, local header or CRC validation failed") from error
    require(named(REQUIRED_FILES, identity) <= set(payload), "ZIP is missing required runtime files")
    if identity["phase"] >= 8:
        require(named(PLAYER_INPUT_DLL, identity) in payload, "Phase 8 native Input System runtime is missing")
    manifest = _json(payload["FILES.json"], "FILES.json")
    require(set(manifest) == set(payload) - {"FILES.json"},
            "Package manifest contains missing, extra or self-referential paths")
    for name, proof in manifest.items():
        _public_path(name)
        require(isinstance(proof, dict) and set(proof) == {"sha256", "bytes"},
                "Invalid package file manifest entry")
        require(type(proof["bytes"]) is int and proof["bytes"] == len(payload[name]) and
                isinstance(proof["sha256"], str) and
                re.fullmatch(r"[0-9a-f]{64}", proof["sha256"]) is not None and
                proof["sha256"] == hashlib.sha256(payload[name]).hexdigest(),
                f"File differs from package manifest: {name}")
    embedded = _json(payload["BUILD-IDENTITY.json"], "BUILD-IDENTITY.json")
    validate_identity(embedded)
    require(embedded == identity, "Package identity differs from trusted receipt")
    runtime = _json(payload["RUNTIME-CHECKS.json"], "RUNTIME-CHECKS.json")
    _validate_runtime(runtime, identity)
    if identity["phase"] >= 7:
        require("FOUNDATION-CHECKS.json" in payload, "Phase 7 packaged foundation proof is missing")
        foundation = _json(payload["FOUNDATION-CHECKS.json"], "FOUNDATION-CHECKS.json")
        validate_foundation(foundation, identity)
        require(receipt.get("foundation") == foundation, "Receipt foundation proof differs from package")
    else:
        require("FOUNDATION-CHECKS.json" not in payload and "foundation" not in receipt,
                "Historical preview contains unsupported foundation proof")
    if identity["phase"] >= 8:
        require("PLAYER-CHECKS.json" in payload, "Phase 8 packaged player proof is missing")
        player = _json(payload["PLAYER-CHECKS.json"], "PLAYER-CHECKS.json")
        validate_player(player, identity)
        require(receipt.get("player") == player, "Receipt player proof differs from package")
        _validate_runtime_inputs(receipt, payload)
    else:
        require("PLAYER-CHECKS.json" not in payload and "player" not in receipt,
                "Historical preview contains unsupported player proof")
    if identity["phase"] >= 9:
        require("PERSISTENCE-CHECKS.json" in payload, "Phase 9 packaged persistence proof is missing")
        persistence = _json(payload["PERSISTENCE-CHECKS.json"], "PERSISTENCE-CHECKS.json")
        validate_persistence(persistence, identity)
        require(receipt.get("persistence") == persistence,
                "Receipt persistence proof differs from package")
    else:
        require("PERSISTENCE-CHECKS.json" not in payload and "persistence" not in receipt,
                "Historical preview contains unsupported persistence proof")
    if identity["phase"] >= 10:
        require("ROUTE-CHECKS.json" in payload, "Phase 10 packaged route proof is missing")
        route = _json(payload["ROUTE-CHECKS.json"], "ROUTE-CHECKS.json")
        validate_route(route, identity)
        require(receipt.get("route") == route, "Receipt route proof differs from package")
    else:
        require("ROUTE-CHECKS.json" not in payload and "route" not in receipt,
                "Historical preview contains unsupported route proof")
    if identity["phase"] >= 11:
        require("WORLD-ACCESS-CHECKS.json" in payload, "Phase 11 packaged world access proof is missing")
        access = _json(payload["WORLD-ACCESS-CHECKS.json"], "WORLD-ACCESS-CHECKS.json")
        validate_world_access(access, identity)
        require(receipt.get("worldAccess") == access, "Receipt world access proof differs from package")
    else:
        require("WORLD-ACCESS-CHECKS.json" not in payload and "worldAccess" not in receipt,
                "Historical preview contains unsupported world access proof")
    if identity["phase"] >= 12:
        require("INVENTORY-CHECKS.json" in payload, "Phase 12 packaged inventory proof is missing")
        inventory = _json(payload["INVENTORY-CHECKS.json"], "INVENTORY-CHECKS.json")
        validate_inventory(inventory, identity)
        require(receipt.get("inventory") == inventory, "Receipt inventory proof differs from package")
    else:
        require("INVENTORY-CHECKS.json" not in payload and "inventory" not in receipt,
                "Historical preview contains unsupported inventory proof")
    if identity["phase"] >= 13:
        require("PROGRESSION-CHECKS.json" in payload, "Phase 13 packaged progression proof is missing")
        progression = _json(payload["PROGRESSION-CHECKS.json"], "PROGRESSION-CHECKS.json")
        validate_progression(progression, identity)
        require(receipt.get("progression") == progression, "Receipt progression proof differs from package")
    else:
        require("PROGRESSION-CHECKS.json" not in payload and "progression" not in receipt,
                "Historical preview contains unsupported progression proof")
    if identity["phase"] >= 14:
        require("COMBAT-CHECKS.json" in payload, "Phase 14 packaged combat proof is missing")
        combat = _json(payload["COMBAT-CHECKS.json"], "COMBAT-CHECKS.json")
        validate_combat(combat, identity)
        require(receipt.get("combat") == combat, "Receipt combat proof differs from package")
    else:
        require("COMBAT-CHECKS.json" not in payload and "combat" not in receipt,
                "Historical preview contains unsupported combat proof")
    if identity["phase"] >= 15:
        require("STORY-CHECKS.json" in payload, "Phase 15 packaged story proof is missing")
        story = _json(payload["STORY-CHECKS.json"], "STORY-CHECKS.json")
        validate_story(story, identity)
        require(receipt.get("story") == story, "Receipt story proof differs from package")
    else:
        require("STORY-CHECKS.json" not in payload and "story" not in receipt,
                "Historical preview contains unsupported story proof")
    if identity["phase"] >= 16:
        require("RESIDENTS-CHECKS.json" in payload, "Phase 16 packaged residents proof is missing")
        residents = _json(payload["RESIDENTS-CHECKS.json"], "RESIDENTS-CHECKS.json")
        validate_residents(residents, identity)
        require(receipt.get("residents") == residents, "Receipt residents proof differs from package")
    else:
        require("RESIDENTS-CHECKS.json" not in payload and "residents" not in receipt,
                "Historical preview contains unsupported residents proof")
    if identity["phase"] >= 17:
        require("PROFESSIONS-CHECKS.json" in payload, "Phase 17 packaged professions proof is missing")
        professions = _json(payload["PROFESSIONS-CHECKS.json"], "PROFESSIONS-CHECKS.json")
        validate_professions(professions, identity)
        require(receipt.get("professions") == professions, "Receipt professions proof differs from package")
    else:
        require("PROFESSIONS-CHECKS.json" not in payload and "professions" not in receipt,
                "Historical preview contains unsupported professions proof")
    if identity["phase"] >= 18:
        require("HOME-CHECKS.json" in payload, "Phase 18 packaged home proof is missing")
        home = _json(payload["HOME-CHECKS.json"], "HOME-CHECKS.json")
        validate_home(home, identity)
        require(receipt.get("home") == home, "Receipt home proof differs from package")
    else:
        require("HOME-CHECKS.json" not in payload and "home" not in receipt,
                "Historical preview contains unsupported home proof")
    if identity["phase"] >= 19:
        require("FARM-CHECKS.json" in payload, "Phase 19 packaged farm proof is missing")
        farm = _json(payload["FARM-CHECKS.json"], "FARM-CHECKS.json")
        validate_farm(farm, identity)
        require(receipt.get("farm") == farm, "Receipt farm proof differs from package")
    else:
        require("FARM-CHECKS.json" not in payload and "farm" not in receipt,
                "Historical preview contains unsupported farm proof")
    if identity["phase"] >= 20:
        require("AREAS-CHECKS.json" in payload, "Phase 20 packaged areas proof is missing")
        areas = _json(payload["AREAS-CHECKS.json"], "AREAS-CHECKS.json")
        validate_areas(areas, identity)
        require(receipt.get("areas") == areas, "Receipt areas proof differs from package")
    else:
        require("AREAS-CHECKS.json" not in payload and "areas" not in receipt,
                "Historical preview contains unsupported areas proof")
    if identity["phase"] >= 21:
        require("ATMOSPHERE-CHECKS.json" in payload, "Phase 21 packaged atmosphere proof is missing")
        atmosphere = _json(payload["ATMOSPHERE-CHECKS.json"], "ATMOSPHERE-CHECKS.json")
        validate_atmosphere(atmosphere, identity)
        require(receipt.get("atmosphere") == atmosphere, "Receipt atmosphere proof differs from package")
    else:
        require("ATMOSPHERE-CHECKS.json" not in payload and "atmosphere" not in receipt,
                "Historical preview contains unsupported atmosphere proof")
    if identity["phase"] >= 22:
        require("COMPLETION-CHECKS.json" in payload, "Phase 22 packaged completion proof is missing")
        completion = _json(payload["COMPLETION-CHECKS.json"], "COMPLETION-CHECKS.json")
        validate_completion(completion, identity)
        require(receipt.get("completion") == completion, "Receipt completion proof differs from package")
    else:
        require("COMPLETION-CHECKS.json" not in payload and "completion" not in receipt,
                "Historical preview contains unsupported completion proof")
    require(receipt.get("success") is True and receipt.get("rawLogsPublished") is False and
            receipt.get("godotSavesUsed") is False, "Receipt failed isolation/privacy checks")
    require(receipt.get("checks") == runtime["checks"], "Receipt runtime checks do not match package")
    for field in ("frames", "graphicsDeviceType", "captureMode", "editorVersion"):
        if field in receipt:
            require(receipt[field] == runtime[field], f"Receipt {field} differs from runtime proof")
    if "phase" in receipt:
        require(type(receipt["phase"]) is int and receipt["phase"] == identity["phase"],
                "Receipt phase differs from embedded identity")
    for name in named(PE_FILES, identity):
        _validate_pe(payload[name], name)
    try:
        app_info = payload[named("BlueMapUnityProbe_Data/app.info", identity)].decode("utf-8-sig").splitlines()
    except UnicodeError as error:
        raise PackageError("Player app.info is invalid UTF-8") from error
    require(app_info == [company_name(identity), player_name(identity)],
            "Packaged player app.info has the wrong isolated identity")
    require(payload["LEESMIJ.txt"] == _instructions(identity), "Package instructions differ from identity")
    return {
        "schemaVersion": 1, "success": True, "phase": identity["phase"], "identity": identity,
        "package": {"file": path.name, "sha256": package["sha256"], "bytes": path.stat().st_size,
                    "files": len(payload), "uncompressedBytes": total},
        "runtimeChecks": len(runtime["checks"]), "architecture": "Windows-x64-PE32+",
        "extracted": False, "rawLogsPublished": False, "godotSavesUsed": False,
        "trust": "Integrity against supplied receipt and expected source; checksums are not signatures",
    }


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", required=True, type=Path)
    parser.add_argument("--receipt", required=True, type=Path)
    parser.add_argument("--expected-source-commit")
    parser.add_argument("--output", type=Path, help="Optional new JSON verification report")
    args = parser.parse_args()
    receipt = _json(args.receipt.read_bytes(), "receipt")
    report = verify_package(args.package, receipt, args.expected_source_commit)
    if args.output:
        require(not args.output.exists(), "Verification output already exists")
        args.output.write_bytes(_json_bytes(report))
    print(f"UNITY PACKAGE OK: {report['package']['files']} files, "
          f"{report['runtimeChecks']} rendered-player checks; source {report['identity']['sourceCommit']}")


if __name__ == "__main__":
    try:
        main()
    except (PackageError, OSError) as error:
        print(f"UNITY PACKAGE FAILED: {error}", file=sys.stderr)
        raise SystemExit(1)
