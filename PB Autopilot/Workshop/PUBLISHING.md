# Publishing the Route Autopilot on the Steam Workshop

Published: Workshop item 3857092110, https://steamcommunity.com/sharedfiles/filedetails/?id=3857092110

The game publishes the script from its local scripts folder. Everything it needs is set out there already:

`%AppData%\SpaceEngineers\IngameScripts\local\Protogen Systems - Route Autopilot\`
- `Script.cs`: the short form, `Protogen Systems - Route Autopilot (paste this).cs` (61,761 characters; the editor's limit is 100,000)
- `thumb.png`: this folder's `thumb.png` (512 x 512)

Steps, in game (any world with a programmable block):

1. Open a programmable block's **Edit**, then **Browse Scripts**.
2. Pick **Protogen Systems - Route Autopilot** under the local scripts and press **Publish**. The folder's name
   becomes the Workshop title. Accept Steam's Workshop agreement if it asks.
3. On the item's Steam page, **Edit title & description**: paste `Workshop description.txt` (Steam BBCode) as the
   description. Set the visibility to Public when it looks right.
4. Put the Workshop link in the plugin's README (Installing, bugs and questions) and in the hub manifest's
   Description if wanted.

After a change to the script: run `python make-paste.py` in `PB Autopilot`, copy the new
`(paste this)` file over `Script.cs` in the folder above, and publish again from Browse Scripts (it updates the
same item).
