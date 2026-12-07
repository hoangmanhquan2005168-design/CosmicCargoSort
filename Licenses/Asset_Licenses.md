<!-- Targeted Storage/Progress polish 2026-10-28 -->
# Storage/Progress provenance

The seven sprites in `Assets/Art/SceneMainProduction/StorageProgressPolish/` were authored for this project using original procedural gradients and geometry in `SourceArt/SceneMainProduction/StorageProgressPolish/create_assets.py`. No third-party artwork, paid pack or external download is included; no new third-party art license was introduced. Pillow was used as an authoring tool. Existing Space product and star art retains its previous provenance below; source images were not modified. No AI image-generation call was used for these simple UI surfaces. Preview contact sheets are crops of actual project Unity renders.

---

<!-- PremiumUI recovery 2026-10-28 -->
# Premium UI provenance

Seven built-in imagegen calls produced original project UI/environment artwork; no external purchased pack or API fallback. ButtonSoft uses existing project Home/Premium/SquareButton as an edit target; original unchanged. Other inputs contain no Falcon/Dream Games artwork. UI derivatives retain alpha and are documented in prepare_assets.py. Public Falcon/Royal Match screenshots are study-only, not imported or reused in production; their copyright remains with publishers, no redistribution rights claimed. Existing fonts retain their licenses. Full exact prompts/raw originals are in SourceArt/SceneMainProduction/PremiumUI/Generation_Prompts.md and *.raw.png.

---

<!-- Clean UI provenance and licensing -->
# Clean UI provenance and licensing

Updated 2026-10-28. This section supersedes historical UI/board status below.

CleanUI surfaces, glyphs and quiet cargo background are original project-native procedural artwork authored in SourceArt/SceneMainProduction/CleanUI/prepare.py with Pillow; no third-party artwork/license dependency, no purchases, no AI image generation for this pass. Existing Space product/Shelf provenance remains unchanged in prior sections. Existing fonts retained under their existing license. Two public Google Play screenshots downloaded for composition study only into SourceArt, never imported into Assets or reused in production artwork. Their copyright remains with FALCON GAMES; no redistribution license is claimed. Reference: https://play.google.com/store/apps/details?id=com.fc.goods.sort.matching.puzzle.triplemaster&hl=en-US .

---

# Asset sources and licensing register
Updated 2026-10-27. This is an evidence register; unknown origin is not treated as permission.

## Gate 3 additions
- CargoCompartment and CargoBayInterior: original built-in image_gen illustrations created for this project. Exact prompts, tool identity, raw source filenames and date are retained in SourceArt/SceneMainProduction/Gate3/GenerationManifest.json. StarGold is another original built-in image_gen output, recorded in StarGeneration.json; StarEmpty is its blue tonal derivative. No stock license or exclusivity guarantee is invented.
- PanelBlue/PanelCream, HoldingCell/Warning, pause/timer glyphs, progress geometry and contact shadow are original project-native raster artwork generated from editable drawing code in prepare_art.py and prepare_star.py. No external icon library was extracted.
- Home was a world/palette reference. No proprietary game screenshot pixels were cropped into these production assets. No external art pack, purchase or paid subscription was used.
- The four Gate 2 generated product sprites and OFL font below are reused with source/provenance preserved. Tight sprite geometry and atlas packing are import changes, not new third-party artwork.

## Gate 2 additions
- Mini Rocket, Oxygen Tank, Mini Robot and Energy Cell: original outputs of the built-in image_gen tool, generated for this project on 2026-10-27. Source images and exact prompts preserved in SourceArt/SceneMainProduction/ProductsSpace/GenerationManifest.json and raw_product_*.png. Alpha/crop/resize modifications are recorded in prepare_products.py. No stock pack, extracted commercial-game asset, purchased asset or third-party attribution requirement is asserted. These are generated works, not CC0 stock. No legal exclusivity guarantee is inferred.
- Home/user references supplied visual direction only. No pixels were extracted from another game's reference into these sprites.
- Baloo 2 Bold TTF reused from the project; official Google Fonts license and metadata acquired from the sources listed below. Assets/Art/SceneMainProduction/Fonts/OFL-Baloo2.txt retains the copyright and SIL OFL 1.1 notice for source and derived TMP font distribution. SourceArt/SceneMainProduction/Fonts/Baloo2-METADATA.pb records upstream metadata. Neither source family name nor license text was changed.
- No external product pack was downloaded. Rejected food outputs remain archived and are excluded from the production mapping. Legacy atlas provenance remains unresolved for existing uses; the new product family does not retroactively license it.

## Earlier inventory

| Asset family | Provenance evidence | Rights / attribution status | Release action |
|---|---|---|---|
| Supplied Home and gameplay images | User attachments, used for analysis only | Reference permission does not establish redistribution/extraction rights | Never ship or crop as production sprites |
| Existing Home/Shop artwork | Local GenerationPrompts.json and SourceArt folders | Existing generated production history; no third-party pack license inferred | Preserve prompt/source records; owner review remains required |
| Existing ShelfCellVisual mesh/material | Created in the project during prior approved shelf task | Original project-native mesh, no downloaded screenshot artwork | Retain source-generation evidence and prefab path |
| Existing food atlas and older gameplay UI | Existing Assets/Art/Item and Assets/Art/UI files | No matching license/provenance record established in scoped inspection | Obtain provenance or replace approved identities with original artwork before release |
| Kenney packs | Official asset pages explicitly CC0 | Free commercial use; no attribution requirement under CC0; other rights are not waived by implication | Preserve downloaded license/readme if used; not acquired in Gate 1 |
| EXE Mini SciFi UI | Author page explicitly CC BY 4.0 | Commercial use allowed with attribution | Rejected; if later used, record creator, link, license and modifications |
| Baloo 2 | Official Google Fonts repository OFL.txt | SIL OFL 1.1; include copyright/license when redistributing font software | Source-license file must accompany chosen font build |
| Fredoka | Official Google Fonts repository OFL.txt | SIL OFL 1.1; include copyright/license; follow naming conditions for derivatives | Confirm source of the local condensed SDF before redistribution |
| Future generated assets | Built-in imagegen prompts/output metadata | Not yet created under this master task | Record exact prompt, source file, date and integration target; no fabricated stock license |

## Primary sources
- Kenney Space Kit: https://kenney.nl/assets/space-kit
- Kenney Sci-Fi UI: https://kenney.nl/assets/ui-pack-sci-fi
- Kenney UI: https://kenney.nl/assets/ui-pack
- CC0 terms: https://creativecommons.org/publicdomain/zero/1.0/
- EXE author/license statement: https://cjlaserna.itch.io/exe
- Baloo 2 license: https://raw.githubusercontent.com/google/fonts/main/ofl/baloo2/OFL.txt
- Fredoka license: https://raw.githubusercontent.com/google/fonts/main/ofl/fredoka/OFL.txt

No paid account, purchase or subscription is authorized or needed for the proposed route.
