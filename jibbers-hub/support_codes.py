"""Stable support codes and safe recovery guidance, independent of the UI."""
import errno,re,ssl
from urllib.error import HTTPError
def classify(exc,stage='Launcher'):
    message=str(exc);low=message.lower()
    win=getattr(exc,'winerror',None);err=getattr(exc,'errno',None);http=getattr(exc,'code',None)
    if 'close jibbers before activating mods' in low:
        return 'JMS-GAME-02','Jibbers is already running','Close Jibbers before launching another copy or changing installed game files. You can still browse and download content.'
    if win in (112,39) or err==errno.ENOSPC or re.search(r'winerror (112|39)\b',low):
        return 'JMS-DISK-01','Not enough disk space','Free space on the drive containing the Mod Studio profile (usually C:), then retry. Do not delete your maps or save files.'
    if 'game menu failed to load' in low and 'interop' not in low:
        return 'JMS-MENU-04','In-game menu failed to initialize','Restart Mod Studio to install updates. If F8 still fails, export diagnostics; do not delete your profile.'
    if 'interop' in low or ('assembly-csharp' in low and ('load' in low or 'missing' in low)):
        return 'JMS-MENU-01','Game menu dependencies failed to load','Close the game and launcher. In the active profile runtime/BepInEx folder, rename interop to a new backup name; reopen the launcher and allow regeneration. Export diagnostics if it fails again.'
    if win in (5,32,33) or err in (errno.EACCES,errno.EPERM) or isinstance(exc,PermissionError) or re.search(r'winerror (5|32|33)\b',low):
        return 'JMS-FILE-01','A file is locked or access was denied','Close Jibbers and all other launcher windows. Retry; if it persists, restart Windows and check security software protection history. Do not disable antivirus or delete the profile.'
    if 'activation holds' in low or 'another launcher operation' in low or 'maps.activate.lock' in low:
        return 'JMS-LOCK-01','Another operation is using the profile','Close other launcher windows and wait for any map operation to finish. Restart Windows if the lock persists. Do not remove a lock while an operation is running.'
    if http==401 or re.search(r'\b(?:http\s*)?401\b',low):
        return 'JMS-API-401','mod.io authentication was rejected','Open Settings and enter your own valid mod.io API key from mod.io/me/access. Never send your key to support.'
    if http==403 or re.search(r'\bhttp(?: error)?\s*403\b',low):
        return 'JMS-API-403','Access was refused','Check whether you have permission to access the mod and that your mod.io key is valid. Try a different public map.'
    if http==429 or 'rate limit' in low:
        return 'JMS-API-429','Too many requests','Wait a few minutes before retrying; avoid repeated refreshes.'
    if isinstance(exc,ssl.SSLError) or 'certificate' in low or 'tls' in low:
        return 'JMS-NET-02','Secure connection failed','Check the Windows date and time and restart the launcher for updates. If it persists, share diagnostics. Do not bypass certificate checks.'
    if 'session disappeared' in low or 'session is full' in low or 'room full' in low:
        return 'JMS-MP-06','Session is full or no longer available','Refresh multiplayer sessions and choose an available room.'
    if 'absent from mesh-library' in low or 'missing mesh reference' in low or 'missing-mesh' in low:
        return 'JMS-MAP-04','Map is missing required geometry','Try another map. This map package references missing render or collision geometry. Send the mod ID and technical details to support; repeated retries cannot restore absent assets.'
    if 'unsupported .jbrmap version' in low or 'unsupported legacy .jbrmap' in low or 'unsupported-version' in low:
        return 'JMS-MAP-03','Map format is not supported','Update Mod Studio, then try another map or a newer version of this map. Include the mod ID and format when reporting this error.'
    if 'map version' in low or 'map mismatch' in low:
        return 'JMS-MAP-02','Map version does not match','Refresh sessions and select the session again. Both riders must use the same map version.'
    if 'profile recovery' in low or 'earlier change was interrupted' in low:
        return 'JMS-PROFILE-01','An earlier profile change was interrupted','Close Jibbers. Export diagnostics, then choose Restore starting loadout in this dialog or Settings. Keep your profile and backups intact.'
    if 'exited at startup' in low or 'data path was not confirmed' in low:
        return 'JMS-GAME-01','Game failed to start normally','Verify the Steam Demo files, then try the default map in solo mode. Export diagnostics if it still fails.'
    if 'jibbers not detected' in low or 'steam folder' in low:
        return 'JMS-SETUP-01','Game installation not found or incompatible','Install or verify the supported Jibbers Demo through Steam, then select its actual install folder.'
    if isinstance(exc,TimeoutError) or 'timed out' in low or 'connection refused' in low or isinstance(exc,ConnectionError):
        return 'JMS-NET-01','Connection failed or timed out','Check your internet connection. Refresh once; if other players are also affected, report the error code to support.'
    if 'unsupported' in low or 'no supported content' in low or 'map schema' in low:
        return 'JMS-MOD-01','This mod may be unsupported','Try the default map or another known working mod. Include the mod name or ID when reporting this error.'
    return 'JMS-UNKNOWN-01','An unexpected error occurred','Retry once. If the problem continues, copy the technical details or export diagnostics and send them to support.'
