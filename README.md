# Sons of the Forest Dedicated Server

Backup progress world dan file konfigurasi/mod untuk server *Sons of the Forest*. File sensitif seperti `dedicatedserver.cfg`, `ownerswhitelist.txt`, dan folder runtime `game/` tidak disimpan di repo ini.

## Isi Repo

- `saves/DedicatedServer/Multiplayer/0000000001/` — snapshot save slot 1 (`SaveData.zip`, thumbnail, dan marker autosave).
- `docker-compose.yml` — konfigurasi container dedicated server (`jammsen/sons-of-the-forest-dedicated-server`).
- `dedicatedserver.cfg.example` — template konfigurasi server tanpa password asli.
- `mods/FastDeathRespawn/` — source mod client RedLoader untuk skip animasi mati, bangun, revive teman, ambil tas, lepas tali otomatis, respawn dekat lokasi mati, keep inventory, dan restore item di tangan.
- `mods/FinishWalls/` — source mod client RedLoader yang menambah command F1 `finishwalls` (dan `finishwalls all`) untuk menyelesaikan blueprint wall lewat event jaringan resmi ke server.

## Snapshot Save Saat Ini

- Slot: `1` (`DedicatedServer/Multiplayer/0000000001`)
- In-game: Day 49, `19:34`
- Autosave server: `2026-12-29 19:49:24 WIB`

## Restore Save ke Server

1. Hentikan container server terlebih dahulu (`docker compose down`).
2. Salin isi `saves/DedicatedServer/Multiplayer/0000000001/` ke `./game/userdata/Saves/DedicatedServer/Multiplayer/0000000001/`.
3. Pastikan `dedicatedserver.cfg` sudah dibuat dari `dedicatedserver.cfg.example` (ganti nilai `Password`), lalu set `SaveSlot: 1` dan `SaveMode: "Continue"`.
4. Jalankan ulang server (`docker compose up -d`).
