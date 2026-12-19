# KCS for Windows

Double-click **`build\KCS.UI.exe`** to open the Chinese desktop interface. On Windows with WPF and the full .NET Framework 4.x, only this executable needs to be distributed. Put it in a writable folder. It includes the interface, artwork, pinyin index and initial ship catalog. Each recipient can open their own CSV and install game data independently.

![Fleet roster and event tags](preview.png)

[Example roster with the UTF-8 encoding badge](utf8-preview.png)

## Using the roster

1. **打开名单** (Ctrl+O) opens any POI CSV by name. KCS detects UTF-8 with or without a BOM and GBK from the contents. The badge beside the heading shows the encoding. Hover over the filename to check the full path and BOM status. At startup KCS searches beside the executable first, then in its parent folder. Within each folder it checks `KanmutsuListGBK.csv`, `KanmutsuListUTF8.csv`, `KanmutsuListUTF-8.csv` and `KanmutsuList.csv` in that order.
2. Click **设置** next to the event name to change its name, tag count, labels and colors. An imported roster initially has one tag per number through the highest assigned number, including gaps. A roster with no assignments starts with one tag. Move or release ships before reducing the count below their tag number.
3. The list defaults to ascending ship name, with higher levels first for ships sharing a name. Use the sidebar to show all ships, assigned ships, unassigned ships or a single tag. Press Ctrl+F to search. Click column headings to sort.
4. Click rows to toggle selection. The header checkbox selects all matching rows, including those below the viewport. Changing the search or filters clears selection. Choose a destination at the bottom and click **分配贴条** to assign the selected ships. **取消派遣** releases them. **重置全部分配** clears all assignments, including ships hidden by filters.
5. **导出 Excel** (Ctrl+E) saves the whole event to an independent `.xlsx` workbook.

## Tag colors and Excel reports

In **设置**, click the swatch beside a tag name. Pick a preset or enter a six-digit game color such as `#FAE293`. **恢复默认** resets only this tag. Choose **确定** to return to the editor, then **保存** to commit the changes. Older plans use the original palette. Colors follow the tag number through renaming, POI updates, undo, redo and archive restores. The sidebar, row badges, assignment menu and exported tag cells use the same RGB values in both themes.

![Choosing a tag color](color-preview.png)

The desktop application writes Excel files locally using the .NET Framework. It needs no Office installation. Every sheet has a frozen header, frozen identifying columns, filters, calculated column widths and wrapped notes where applicable. The export ignores active filters, selection and trial equipment bonuses.

| Sheet | Contents |
| --- | --- |
| 舰娘分配表 | Assigned ships grouped by tag number, ordered by type, name and descending level for namesakes. Empty tags appear as 暂无分配. |
| 剩余战力 | Fleet totals, the four capability groups and every ship type. Remaining includes unassigned reserves. Available excludes those reserves. |
| 后段预留 | Every favorite or reserved ship, including assigned ships, with its marks, tag and note. A ship with both marks appears once. |
| 未分配舰娘 | All unassigned ships with full planning details. 可用 and 后段保留 distinguish availability. A favorite alone stays available. |

Ship IDs distinguish multiple copies of the same ship. The three lists retain notes as literal Unicode text. The workbook captures the state at export time. Edits in Excel do not update KCS. Continue planning with the original CSV and use activity archives to restore progress.

## Multiple ship types and quick actions

Click **全部舰种** to check multiple ship types. The list includes any selected type, with the other filters applied. Counts show how many ships of each type match the current sidebar scope, search, speed, marks and capabilities. **全选** lets you exclude specific types, and **清空** inside the popup removes the type restriction. Click **完成**, click outside the popup or press Esc to close it.

The selector, ascending **舰种** sort and **剩余战力** table share the order BB, BBV, CV, CVB, CVL, CAV, CA, CL, CLT, CT, DD, DE, SSV, SS, AV, AS, LHA, AO, AR. 潜水空母 (SSV) and 潜水母舰 (AS) have separate entries. Unknown types follow the recognized types. The default name and level sort is unchanged.

![Multiple ship types and counts](types-preview.png)

- **Drag a ship** onto a tag in the left sidebar. The destination lights up. Hold near the top or bottom of the tag list to scroll. Press Esc or release outside a tag to cancel.
- **Right-click a ship** to assign a tag, set or clear a favorite or reservation, edit notes, or release an assignment. A ship's existing tag is disabled if the entire selection is already assigned there.
- Both gestures target the selected batch when started on a selected row. Starting on an unselected row targets that ship alone. The usual reservation and reassignment confirmations still apply. One undo reverses a batch.

![Dragging two selected ships to a tag](drag-preview.png)

![Row actions](menu-preview.png)

## Dark mode

Use **深色模式** above **重置全部分配** on the sidebar. The switch updates the roster, menus, editors, history, POI preview and the open strength panel without changing the selection or creating history entries. The portable app stores this preference in `KCS.UI.theme` beside the executable. When the program directory is read-only, the choice lasts for the current session. Native Windows dialogs use the system appearance.

![Dark roster with light cruisers and destroyers selected](dark-preview.png)

## Updating from POI

1. Export a complete roster for the same account from POI to a **separate CSV**. Keep the current activity roster in place. Use a GBK export if you also need the console application.
2. With the current roster open, click **POI 更新** and select the new export. **打开名单** switches to a different roster with its own settings and history.
3. Review the preview. Matching uses the unique POI ship instance ID, so level changes, remodels, duplicate names and row order do not affect identity. The preview groups changes by conflict, update, addition and disappearance. A remodel can also have a tag conflict.
4. Resolve conflicts individually or in bulk. If any ships disappeared, review **消失** and check the acknowledgement before continuing. Close the window to cancel without writing any changes.
5. Check the encoding change shown in the preview and click **确认更新**. KCS merges the new data into the current filename, using the export's column layout, row order, encoding, BOM choice and quoting. The source export remains unchanged. One undo restores the previous roster, encoding and settings.

| Current tag | POI tag | Result |
| --- | --- | --- |
| Assigned | Empty, NA or 0 | Keep the preassignment |
| Unassigned | Assigned | Use the POI tag |
| Assigned | Different assigned tag | Default to **保留当前** or select **采用 POI** |
| Same | Same | Keep the matching tag |

New IDs inherit the POI data. Favorites, reservations, notes and event labels stay with the working roster. A missing ship leaves the active list and statistics after confirmation. Its marks and planned tag are retained by ID. If the ID returns, the same merge rules apply. **重置全部分配** also clears saved assignments for absent IDs.

![POI update preview using a sample roster](update-preview.png)

## History and activity archives

Click **历史记录** to the left of **剩余战力**. Use **Ctrl+Z** to undo and **Ctrl+Y** to redo. Text boxes keep their own editing shortcuts. The history includes assignments, releases, resets, marks, notes, event settings, POI updates and archive restores. Undo and redo remain available after restarting. A new edit clears pending redo steps.

- **创建存档** saves the current roster, event settings, tags, marks and notes under the name you enter. Archives are independent of the undo position. **恢复** restores the roster and activity as a new undoable operation while retaining the current training settings.
- **Delete a step** with its trash button. Removing an applied step reverses its effect and reapplies later edits by ship ID and changed field. A later full archive restore or external replacement still takes precedence. Removing a pending redo step leaves the current roster alone.
- **Delete an archive** with its own trash button. The current roster and other archives are unaffected. Deletions require confirmation and cannot be undone. Create a named archive first if you may need the current version.

![History and named archives on a sample roster](history-preview.png)

## Ship marks and notes

Use the controls beside a ship's name. The star and lock are independent and save immediately.

| Control | Effect |
| --- | --- |
| Gold star · 关键舰娘 | Add the ship to your favorites. The ship remains available for assignment. |
| Purple lock · 保留至后段 | Set the ship aside. Assigning a batch that includes reserved ships requires confirmation. Cancelling leaves the whole batch selected. |
| Pencil · 自定义备注 | Edit a multiline note or change both marks. Clear the text and save to remove a note. |

Select multiple rows and click **标记** at the bottom to edit them together. A check turns a mark on for all selected ships, an empty box turns it off, and a dash preserves individual settings. Batch notes stay intact unless you check **统一替换备注**.

Use **舰娘标记** to filter by favorite, reserved, has notes, unreserved or any mark. The search box also matches note text and pinyin. Assigning, releasing or resetting assignments preserves the marks and notes.

![Marks on a sample roster](marks-preview.png)

## Fleet training

Open **舰队培养** above **适性管理**. On first use, including upgrades from a compatibility-only database, choose **检查游戏更新** or **导入 Start2.json** and apply the preview. Training data shares the game database and version history. It is downloaded on request or imported locally and stays available offline.

- **舰娘图鉴** groups forms along remodel routes, including name changes, class changes and cycles. Counts reflect the current CSV. Ignoring an unowned ship hides it from the default list without changing completion. Duplicate counts distinguish families from extra copies.
- **改装一览** shows routes, directional costs, equipment eligibility and base stats. Resolve ambiguous forms manually for each POI instance. Reconfirm after any change the CSV cannot distinguish. The sidebar count excludes held forms and untargeted reversible conversions.
- **培养计划** tracks a level or a remodel with an optional higher target level, priority and note per POI ID. Imports move finished goals to **已完成**. Missing ships remain listed separately. Changes are undoable and stored in the roster's XML sidecar.
- **资源统计** totals remaining planned steps or just the next step for ships in the sidebar count. Only Start2 costs are available. Level eligibility does not guarantee sufficient materials. The training window exports a separate four-sheet workbook.

## Managing form compatibility

Open **适性管理** above the night mode switch or use **编辑舰娘适性** from a ship's context menu. The editor uses the full normalized remodel name and the ship type. All copies with that pair share a rule, including ships in other rosters. Two forms with identical POI names and types cannot be distinguished from those columns. Ship instance IDs continue to identify individual assignments, marks and notes.

![Offline compatibility catalog](ability-preview.png)

- Search by name, kana, pinyin, initials, or type code. Filter the catalog by **当前名单**, **仅自定义** or **名单待确认**. The POI update preview counts each incomplete form once. Choose **更新后立即维护** to open that list after applying the update. **稍后处理** keeps a reminder on the sidebar.
- Click **编辑** or double-click a row. Set each of 大发, 内火艇, 运输桶, 水战 and 水爆 to inherit, allow or disallow. Changing 大发 updates both landing and transport. Use **恢复默认** and save to clear all overrides for this form. Use **新增形态** for an unlisted form, even before you own it.
- Unlisted forms start with five unknown fields. Each saved positive flag counts immediately. A question mark alongside a positive flag indicates the other field is unknown. With no confirmed positive and at least one missing flag, the corresponding filter category is **未知**. The negative filters require two confirmed negatives.
- The three threshold controls accept integers from 0 through 999. The comparison is strictly greater than the saved number. **默认值** fills in 60, 100 and 30. **应用阈值** saves. On an individual form, **始终计入** or **始终排除** takes precedence over both the numerical ASW test and trial gains, even when POI omits ASW.
- Saves refresh the open roster, active filters, strength panel and subsequent Excel reports. The database is independent of the activity timeline and named archives. Its own **版本记录** keeps ten preceding versions. Pick one to review the difference and restore it as a new version.

![Editing a single remodel](ability-edit-preview.png)

The app embeds the form index in `ShipForms.txt`. It uses type, name and kana from the [KCWiki public master data](https://api.kcwiki.moe/start2) retrieved on 2026-12-15, with named 宗谷 variants. Initial rules come from `Landing.cs` and `Capabilities.cs`. The application works offline.

### Checking game data

![Preview of a local Start2 update using example data](start2-preview.png)

- In **适性管理**, **检查游戏更新** makes one user-initiated HTTPS request to the [KCWiki Start2 endpoint](https://github.com/kcwikizh/kcwiki-api/wiki/Start2-Data). No roster, account or rules are sent. There are no automatic startup checks. For offline use, **导入 Start2.json** reads the same complete UTF-8 data locally. Both accept a raw master object or an api_data envelope, with an optional svdata= prefix, up to 16 MiB.
- Review new forms, equipment changes and conflicts before applying. **仅自定义冲突** shows both local and proposed values. **保留全部自定义** is the default. **覆盖冲突项并跟随游戏** removes only conflicting overrides after typing **确认覆盖**. A matching explicit override stays pinned. Cancelling, failing validation or checking unchanged data creates no version. The check compares the game data used by KCS. It does not patch the executable.
- The import reads player forms with a positive api_sortno. A ship-specific api_mst_equip_ship list takes precedence over the entire class list in api_mst_stype. A null value allows that category, an array limits it to the specified equipment, and an absent entry in a ship-specific list excludes the category. Category IDs 24, 46, 30, 45 and 11 cover the five equipment filters. The drum filter checks item 75. An empty normal slot count prevents equipment use. The air filters require capacity above zero. Hover over the form to see model restrictions. Extra-slot exceptions and individual ship stats are outside this import.
- Master IDs allow unambiguous renames to inherit rules without deleting the original. Missing records retain their last known defaults. For several forms sharing the same POI name and class, a conflicting flag remains unknown. The POI merge continues to handle each owned ship's level, remodel and assignments. The ASW and luck thresholds remain independent.
- **应用更新** stores the normalized game data and prior version in the local database. The JSON can then be discarded. **版本记录** previews a rollback. When both game data and personal settings differ, the default restores game data only. To restore the whole snapshot, check **同时恢复该版本的自定义适性和全局阈值**. XML import and rollback also require **确认覆盖** before replacing existing custom values.

![Explicit confirmation before changing custom rules](start2-warning.png)

### Sharing and backing up rules

The first change creates `build\KCS.Abilities.xml` beside the executable. Back up this file separately to keep the current rules and their history. F5 reloads external changes. Invalid files leave the last successfully loaded rules in use. Check the sidebar warning and correct or restore the file before saving.

**导出 XML** offers two file types in the Save dialog. The default includes only custom fields and global thresholds. A full export also shows every known form's effective fields. Neither export includes the user's roster, IDs, assignments, marks, notes or past versions.

Use **导入 XML** to preview a field-by-field merge. The default retains conflicting local overrides. **采用导入值** gives conflicts to the shared file. Omitted fields are preserved in both modes. Check **同时导入全局阈值** to include the file's thresholds. A full snapshot marks inherited fields with `defaults` so matching built-ins remain editable by later app updates. The preview compares values against the installed catalog.

For batch maintenance, start with an exported XML. In a `form` element, `name` and `type` identify a remodel. Optional `daihatsu`, `special`, `drum`, `fighter`, `bomber` and `asw` accept `true` or `false`. Only include the fields to change. The following example uses a fictional test form.

```xml
<abilities format="1">
  <current escort="60" other="100" luck="30" source="示例">
    <form name="示例舰改二" type="驱逐舰" daihatsu="true" special="false" />
  </current>
</abilities>
```

## Remaining strength

Open **剩余战力** at the top right to see the entire roster, independent of the list filters. Leave the window open while changing assignments or marks to see the counts update. Click a count to return to the matching ships. This replaces the current filters and clears any trial gain.

**剩余** counts unassigned ships, including those being held for later. **其中保留** counts the reserved ships among them. **可调配** counts the remaining ships with no reservation. A reserved ship that has already been assigned is counted once under **已分配**. A star alone does not change these counts.

The four cards show remaining ships out of all eligible ships. One ship can appear on several cards. The table below groups ships by type.

| Card | Rule |
| --- | --- |
| 对陆舰 | Eligible for either landing craft family |
| 先制对潜舰 | Per-form override or POI 对潜 above the configured threshold, excluding trial gains |
| 高运舰 | Current POI 幸运 above the configured threshold |
| 运输舰 | Eligible for 大发 or 运输桶 |

Missing stats are excluded unless a form has an explicit ASW override. A dash means no ship has usable data for that card. A zero means data was present and no ships matched.

![Remaining strength by capability and ship type](strength-preview.png)

## Filtering by 对陆能力

Select **未分配**, choose **駆逐艦** or enter `DD`, then select **有适性** to see unassigned destroyers eligible for either game equipment family. Each count reflects the current sidebar scope, search, class and speed. Click the **对陆能力** column to group ships by badge.

| Filter | Matching badges |
| --- | --- |
| 全部 | All forms, including 未知 |
| 有适性 | At least one confirmed positive |
| 双对陆 | Purple 双对陆 |
| 可带大发 | 双对陆, 仅大发 and 大发＋? |
| 可带内火艇 | 双对陆, 仅内火艇 and 内火＋? |
| 无舟艇适性 | Gray 无舟艇适性 |
| 未知 | No confirmed positive with at least one unconfirmed field |

![Unassigned destroyers filtered by landing craft eligibility](landing-preview.png)

The offline rules in `Landing.cs` follow the [KanColle Wiki compatibility table](https://wikiwiki.jp/kancolle/装備最大値/大発系装備早見表/テーブル) checked on 2026-12-15. They compare the two landing craft families independent of the items currently equipped. Submarines also have a class rule. Use **适性管理** to add new forms or override the rules without rebuilding. The Excel report includes the resulting labels. The POI roster keeps its original columns.

## Combining capabilities

The **其他能力** row works with 对陆能力, the sidebar, search, ship type and speed. A ship must meet every selected condition. Each option's count previews its results with the other filters applied. **清空** resets the filters and trial while keeping the current sidebar category. Click any of the four column headers to sort. Hover over a cell for details.

| Control | Selection rule |
| --- | --- |
| 先制对潜 | Default numerical limits are above 60 for 海防艦 and above 100 for other classes. Per-form overrides take priority. |
| 高运 | Current POI 幸运 must exceed the configured threshold, initially 30. |
| 输送能力 | Choose either family, 大发, 运输桶, both (大发＋运输桶), or neither. |
| 制空能力 | Choose either family, 水战, 水爆, both (水战＋水爆), or neither. |

**换装试算** appears when 先制对潜 is checked. The POI value already includes the current loadout. Leave 对潜净增 at 0 for the current roster, or enter the expected nonnegative net gain for a hypothetical equipment change. This same gain is applied to every candidate. For example, a destroyer with 97 needs 4 more points to pass 100. The table keeps the original value and shows 需 +4 for this potential match. The summary separates current matches from additional candidates. Unchecking 先制对潜 clears the gain. This is a numerical planning aid and does not verify equipment inventory, slot limits or other in-game activation conditions.

Unknown or absent stat values appear as a dash. A filter is disabled if the roster has no usable data or override for that stat. Trial values and eligibility never write to the CSV or event plan.

![High luck and ASW trial](asw-preview.png)

**Transport and air eligibility** use offline class and remodel rules in `Capabilities.cs`. They indicate compatibility independent of current equipment and do not estimate TP or air-control points. Single-family choices include dual-capable ships. Zero-capacity forms are excluded from air eligibility. Hover over restricted models to see which aircraft count. The compatibility snapshot may need updates after game changes.

The rules were checked on 2026-12-15 against the KanColle Wiki entries for [landing craft](https://wikiwiki.jp/kancolle/装備最大値/大発系装備早見表/テーブル), [transport drums](https://wikiwiki.jp/kancolle/ドラム缶%28輸送用%29), [supply ship exceptions](https://wikiwiki.jp/kancolle/艦船最大値/補給艦上位早見表/テーブル), [日枝丸改](https://wikiwiki.jp/kancolle/日枝丸改), [seaplane fighters](https://wikiwiki.jp/kancolle/Ro.44水上戦闘機) and [seaplane bombers](https://wikiwiki.jp/kancolle/瑞雲). Details for [神州丸](https://wikiwiki.jp/kancolle/神州丸), [神威](https://wikiwiki.jp/kancolle/神威), [平安丸](https://wikiwiki.jp/kancolle/平安丸) and [Valiant改](https://wikiwiki.jp/kancolle/Valiant改) cover remodel and capacity exceptions.

![Unassigned ships with transport and both seaplane types](capabilities-preview.png)

## Searching in Chinese

| To find | Try entering |
| --- | --- |
| 雪風改二 | `雪风`, `雪風`, `xuefeng`, `xuě fēng`, `xf`, `xuef` or `雪feng` |
| 長門改二 | `长门`, `changmen`, `zhangmen` or `cm` |
| 武蔵改二 | `武藏`, `wucang` or `wuzang` |
| 駆逐艦 | `驱逐舰`, `驅逐艦`, `quzhujian` or `DD` |

Single Han characters match their simplified, traditional and supported Japanese forms. Multi-character queries also match homophones. Pinyin accepts initials, prefixes and common spelling variants such as `sh/s` and `n/ng` endings. Results may include more than one name. Use the full uppercase type code for an exact class filter. Kana, partial IDs and exact IDs such as `#1474` still work.

The executable embeds `Pinyin.txt`, generated offline with the Windows ICU Traditional-Simplified and Han-Latin transforms. Each line groups characters by syllable, with variants of a single character sharing one token. `PinyinQuery.cs` supplies additional readings and Japanese forms. The optional `tools\Make-Pinyin.ps1` script regenerates the table on Windows with ICU. Regular builds use the bundled table.

## Saving and compatibility

- Assignment changes immediately update the open CSV’s fifth field, 出击海域. Each CSV write saves the preceding CSV in `.bak`. Use the history window to restore the roster and metadata together.
- Each roster's compressed `<roster>.kcs.history` file stores the timeline, undo position and named archives. It is created on the first change or manual archive. Back up the CSV, `.kcs.xml` and `.kcs.history` together. If you rename the CSV, keep the two sidecar filenames in sync. History can contain older notes and roster data.
- Use one editor at a time. KCS checks the roster, settings and history before writing. Press F5 to reload external edits. When existing history differs from the open files, it shows an **外部更改** entry. Undoing or redoing this entry replaces the full roster and settings after confirmation.
- Saving event settings, marks or notes creates `<roster>.kcs.xml` next to the CSV. The GUI stores the event name, tag labels, custom colors, empty tags and ship marks in this file. Marks use the POI ship instance ID, so two copies of the same ship can have different notes. Keep this file with the corresponding roster when moving or backing it up. Avoid sharing it between accounts, as their IDs can overlap. The console ignores it.
- The console expects the original GBK POI format and fixed filename. The GUI also accepts UTF-8, quoted fields and empty cells. Assignment edits preserve encoding and BOM status. The reader checks the positions of the ID, name, area, type, speed and level columns, accepting Simplified Chinese and common Traditional Chinese and Japanese header variants. IDs must be unique positive integers. Areas are numbered 1–998, with 0 for unassigned.

## Build and test

From the project directory on Windows with .NET Framework 4.x MSBuild and WPF installed, run the following commands in PowerShell.

```powershell
.\ui\build.cmd
.\ui\tests\test-roster.cmd
.\ui\tests\test-ui.cmd
.\ui\tests\test-standalone.cmd
```

The standalone check starts the app in a fresh directory containing only the EXE. Optionally pass a full Start2.json path relative to the project root to exercise import, restart, duplicate detection and rollback with real data. Run `.\ui\tests\test-standalone.cmd --online` to make a live KCWiki request. The regular UI suite uses local fixtures and checks conflict protection, cancellation, invalid input, rename handling, independent rollback and byte-for-byte preservation of activity data.

The GUI build writes `build\KCS.UI.exe` independently of the C Makefile. Data tests use temporary fixtures and copies. They cover ID-based imports, GBK and UTF-8 round trips, conflict decisions, returning IDs, selective history removal, branches, archive restores, concurrent edits and failed-write rollback.

Use `.\ui\tests\test-ui.cmd --benchmark` to time combined filter changes and favorite saves on a fresh copy of the roster. After warm-up, the script reports the median of 101 filter changes and 31 favorite changes. Use the same roster and machine for comparisons. The timings exclude screenshot rendering.

Run `.\ui\tests\test-ui.cmd --training C:\data\Start2.json` with a complete local master file. An optional third argument supplies a PNG path for layout previews. The test uses a temporary app directory, a roster copy and a small synthetic POI fleet.

The desktop app saves the roster and event settings through `FleetHistory`. Only the roster tests compile `tests\LegacyRoster.cs`, which contains the older direct-write and CSV report routines used for compatibility checks.

The offscreen UI test uses the bundled roster or a replacement with at least two types, two speeds and one unassigned ship. It checks the update preview, missing-ship confirmation, history and archive controls, settings, marks, filters, live statistics, type selection, theme persistence, drag targets and row menu actions. It opens an exported workbook to check tag colors, sheet structure, filters, frozen panes, statistics and multiline notes. Pass `ui\obj\preview.png` to render the views and save local test workbooks next to the screenshots.
