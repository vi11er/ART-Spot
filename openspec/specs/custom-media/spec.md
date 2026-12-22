# Custom Media and Profiles Specification

## Purpose
Поддержка пользовательских видео/фото/аудио и новых детекторов без дублирования тяжёлых файлов и без смешивания личных настроек с общей папкой утилиты.

## Requirements

### Requirement: User Profile Isolation
Personal settings (saved cameras, credentials, custom media paths, proof folder, theme, New Year mode) SHALL be stored in `%APPDATA%\DetectorQALab\config.json` (or `data\config.json` in portable mode).

#### Scenario: Sharing utility folder with colleagues
- **WHEN** the user copies the application directory (`DetectorQALab.exe`, `ui\`, `media\`, `start.bat`, `build.bat`) to another machine
- **THEN** the colleague starts with a clean personal profile while preserving all bundled presets

### Requirement: Custom Detectors and Files by Reference
The «Свои файлы» modal SHALL allow adding files to existing bundled detectors, creating custom detectors, and scanning local folders directly by path reference.

#### Scenario: Adding media to an existing detector
- **WHEN** the user attaches local video/image files to an existing detector preset
- **THEN** the utility SHALL store only the path references in user config and include those files in the detector's stand playlist
