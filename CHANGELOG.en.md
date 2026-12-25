# X Markdown changelog

## 1.0.8

2026-12-26

- Avoid reading the exiting editor's process memory when locating the installed application.
- Show the percentage reported by Windows Installer and prompt to save changes before updating. Choose whether to restart the editor.
- Confirm an update once from either entry point. Keep all windows open until every document is ready and stop the update if a save is cancelled.
- Restore files, window positions and view modes after updating and restarting. Older windows must be saved and closed manually.
- Preserve selected text when entering Markdown delimiters for bold, strikethrough, inline code and math.

## 1.0.7

2026-12-25

- Fix the hovered Update log button so its label is centered and the focus ring is balanced.
- Keep the changelog title fixed while the body scrolls, using the same thin scrollbar as other panes.

## 1.0.6

2026-12-25

- Refine automatic update checks: check after each launch, at most once per hour when relaunching; while running, the interval grows from 15 minutes to 24 hours.
- Retry failed checks after 5 minutes, 15 minutes, 1 hour and 4 hours. Upgrading to a new version resets the last check time.
- Rotate the update signing key. Users on 1.0.5 must install this release manually; automatic checks resume from 1.0.6.

## 1.0.5

2026-12-25

- Use Tab and Shift+Tab to indent and outdent one or more lines in the source editor.
- Wrap selected text with brackets, quotes or Markdown markers. Turn this off in Settings → Editing.
- Explain why saving failed and keep the edits. Retry or save elsewhere using evenly spaced buttons.
- Use the active theme color when hovering over view controls and other buttons.
- Show the release date below each version number, including earlier releases.

## 1.0.4

2026-12-25

- Check stable releases, verify downloads and prompt before installing. Show the release date in About.
- View download progress, average speed and source from the toolbar or About. Cancel a download, install later or skip a version.
- Support custom HTML anchors and multiline formulas. Preserve common currency expressions.
- Add a collapsible outline with article title detection and mouse wheel depth control.
- Customize each heading size and choose from redesigned theme cards.
- Detect external changes before saving and offer reload, save as or overwrite.

## 1.0.3

2026-12-02

- Fix relative images in documents and HTML tables.

## 1.0.2

2026-11-24

- Support single line breaks, automatically reload external edits and redesign About.

## 1.0.1

2026-11-23

- Fix high-DPI blurring and the white edge above dialogs.

## 1.0.0

2026-11-22

- Initial Windows Markdown editor with source, split and preview modes.
