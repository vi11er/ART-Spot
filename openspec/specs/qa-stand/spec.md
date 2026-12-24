# QA Stand Specification

## Purpose
Локальный веб-стенд прогона видео, изображений, редких звуков и анимированных автономеров для тестирования детекторов IP-камер на втором мониторе.

## Requirements

### Requirement: Detector Preset Playback
The stand SHALL play bundled detector media presets in loop/slideshow mode on `/stand` and synchronize controls (`Auto`, `Stop`, `Pause`, `Prev`, `Next`, fullscreen `F`) with the main UI.

#### Scenario: Silent playback for non-audio detectors
- **WHEN** the user selects any video detector preset other than `RSD` (Rare Sound) or a custom audio preset
- **THEN** the stand video player SHALL keep audio muted (`muted = true`) so test videos do not play sound

#### Scenario: Stand media switching without reopening window
- **WHEN** the user switches to a different detector or preset while `/stand` is open
- **THEN** the stand window SHALL immediately load and display the newly selected media without requiring window restart

### Requirement: LPR Plate Animation
The stand SHALL render cropped license plate images by region (`Россия`, `СНГ`, `Арабские`, `США`, `Европа`) with configurable zoom/motion animation, display duration, and black gap interval.

#### Scenario: Black gap isolation between LPR and slideshow
- **WHEN** the user finishes an LPR session and starts a non-LPR preset
- **THEN** the stand SHALL restore the user-configured slide duration and black gap interval

### Requirement: Preserve Pause State Across Manual Navigation
When the stand is paused, stepping manually with `next`, `prev`, or `goto` SHALL preserve `Paused = true` and keep newly loaded video, LPR animation, or audio paused while rendering the first frame of a newly loaded video.

#### Scenario: Stepping to next or previous item while paused
- **WHEN** the stand is paused (`Paused == true`) and the user triggers `next`, `prev`, or `goto`
- **THEN** the stand SHALL switch to the target item, keep `Paused == true`, and leave video/audio/animation playback paused
