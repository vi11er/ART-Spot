## ADDED Requirements

### Requirement: Preserve Pause State Across Manual Navigation
When the stand is paused, stepping manually with `next`, `prev`, or `goto` SHALL preserve `Paused = true` and keep newly loaded video, LPR animation, or audio paused while rendering the first frame of a newly loaded video.

#### Scenario: Stepping to next or previous item while paused
- **WHEN** the stand is paused (`Paused == true`) and the user triggers `next`, `prev`, or `goto`
- **THEN** the stand SHALL switch to the target item, keep `Paused == true`, and leave video/audio/animation playback paused
