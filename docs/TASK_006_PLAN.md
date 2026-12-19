# Task 006 implementation plan

1. Verify single-record Generation I list framing and binary round trips against the installed engine. Reject uncertain layouts. Keep engine types inside the adapter.
2. Start from the v2 collection graph and its retained save observations. Apply changes to private copies and publish only validated batches. Keep historical slot references when removing a box. Explicitly distinguish a new acquisition from an associated observation.
3. Implement local sprite keys, presentation selection, search, filters and ordering. Reuse Task 004 controls and visual tokens for the inspector, slot grid, import preview and export review.
4. Exercise interrupted and failed operations, synthetic imports, exports and restarts. Capture app screenshots with synthetic data and document limits. Leave editing, trading and generation conversion disabled.
