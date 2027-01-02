# Guixu Workshop Uploader CLI

Lightweight, agent-friendly CLI for validating, packaging, and publishing mods for **Guixu: Mortal Realm** (Steam AppID `5264930`).

## Build

```bash
dotnet build tools/workshop-uploader/GuixuWorkshopUploader.csproj -c Release
```

## Commands

### 1. Validate (`mod.json`, `preview.png <= 1 MB`, `code/*.dll` detection)
```bash
dotnet run --project tools/workshop-uploader/GuixuWorkshopUploader.csproj -c Release -- \
  validate --mod-dir mod --json
```

### 2. Pack distributable `.zip` (`<modId>-<version>.zip`)
```bash
dotnet run --project tools/workshop-uploader/GuixuWorkshopUploader.csproj -c Release -- \
  pack --mod-dir mod --out dist --json
```

### 3. Check Steam connection (read-only)
```bash
dotnet run --project tools/workshop-uploader/GuixuWorkshopUploader.csproj -c Release -- \
  status --json
```

### 4. Publish new Workshop item (`--create` writes `workshopId` back into `mod.json`)
```bash
dotnet run --project tools/workshop-uploader/GuixuWorkshopUploader.csproj -c Release -- \
  upload --mod-dir mod --create --tags Balance,Code --visibility unlisted --json
```
*(Omit `--dry-run` when ready to publish; use `--dry-run` to preview staged directory and metadata.)*

### 5. Push a new release to an existing Workshop item
The default bilingual title is `name / nameEn` (Chinese first). Use `--title` for a custom title and `--description-file docs/workshop-description.bbcode` to publish the full listing.

```bash
dotnet run --project tools/workshop-uploader/GuixuWorkshopUploader.csproj -c Release -- \
  upload --mod-dir mod --description-file docs/workshop-description.bbcode --change-note "v0.1.1: ..." --json
```

### 6. Change only the description of an existing item
Leaves the mod files alone, so players download nothing and keep their settings.

```bash
dotnet run --project tools/workshop-uploader/GuixuWorkshopUploader.csproj -c Release -- \
  describe --mod-dir mod --description-file docs/workshop-description.bbcode --json
```

## Steamworks Native Library Resolution
- **Linux**: checks `--steam-lib`, `GUIXU_STEAM_API_LIB`, adjacent `libsteam_api.so`, `$HOME/.local/share/Steam/steamapps/common/GuixuMortalRealm/libsteam_api.so`, and `$HOME/.local/share/Steam/linux64/steamclient.so`. (Because Guixu currently only ships Windows `steam_api64.dll`, Linux uploaders should pass a Steamworks SDK `libsteam_api.so` via `--steam-lib` or `GUIXU_STEAM_API_LIB`.)
- **Windows**: checks `--steam-lib`, `GUIXU_STEAM_API_LIB`, adjacent `steam_api64.dll`, and the game's `data_Xgame_windows_x86_64/steam_api64.dll`.
