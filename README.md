# Contrax

![Contrax dashboard with an Xbox controller connected, showing live stick coordinates, trigger pressure, and controller actions](docs/interface.png)

Run `Contrax.exe` with its accompanying DLLs on Windows x64 with the .NET 10 Desktop Runtime. SDL3 handles controllers over USB and Bluetooth. Contrax includes [Giphurs](https://www.1001fonts.com/giphurs-font.html) by the Giphurs Project Authors under the SIL Open Font License (see `Fonts/OFL.txt`).

## Input Mode

Enable **Input Mode** on the controller you want to use, then focus the destination window. One controller controls the desktop at a time. Input Mode starts off each time a controller connects. Other apps can still receive gamepad input directly.

| Default control | Action |
|---|---|
| Right stick | Move pointer |
| LB / RB (L1 / R1) | Left / right click, hold to drag |
| Both together | Middle click |
| Menu / Options | Show or hide the keyboard |
| Select (Xbox View / PlayStation Share or Create) | Ask to turn Input Mode off. A / Cross confirms, B / Circle cancels. |
| D-pad / left stick | Move keyboard selection |
| A / Cross | Type the selected character or activate a command |
| B / Circle | Backspace |
| X / Square | Insert a space while the keyboard is open |
| Y / Triangle | Select all and backspace in the focused app |

**Show Keyboard** also works independently of Input Mode. Click a text field in another app before typing. Use the symbol pad on the right for punctuation. Shift changes the next character, and Caps Lock toggles uppercase letters. Clear affects the entire focused field, including text entered earlier. Use **Done** to dismiss the keyboard. While the keyboard is visible, keyboard controls take priority and quick shortcuts pause.

## Change Keybinds

The editor replaces the controller list in the main window. Select **Save changes** to apply bindings, or use the back arrow, **Cancel**, or Escape to return without saving.

Hover over a control to see its name and assignment. Click to edit it. On each stick, the center assigns the stick click and the outer ring assigns movement. One stick must move the pointer. The other can act as a keypad, scroll vertically or trigger a single action when moved halfway in any direction.

Select a stick's outer ring → **Assign Keyboard Action** → **Make keypad**. Up, left, down and right default to W, A, S and D. Click a direction and press a replacement key, then choose **Assign** and **Save changes**. Tilting the stick holds the corresponding key, diagonals hold two keys, and centering releases them. If you turn the pointer stick into a keypad and the other stick is free, the pointer moves to the other stick. If it already has a binding, choose where to assign the pointer before saving.

- **Orange — Mouse:** select a click or scroll direction. Choose **Custom** and click in the window to capture a mouse button, including the two side buttons, or scroll the wheel. Hold a scroll binding to repeat.
- **Cyan — Keyboard:** choose **Press** and press the keys of a combination in order. Enter confirms, and **Add Enter** includes Enter in the combination. **Quick text** sends literal Unicode text.
- **Purple — Custom:** assign Show Keyboard or Input Mode Off. The latter prompts for confirmation and never enables Input Mode.

Esc cancels capture. Left click, right click, pointer movement and Show Keyboard must be assigned before saving. Assigning one of these actions moves it from its previous control. Press the two click buttons together for middle click, or assign a separate middle button.

**Repeat** runs an action while held. **Toggle** starts repeating on the first press and stops on the next. Switching either one on turns the other off. Switch both off for a single action or normal click-and-drag. Scroll buttons default to Repeat. These settings apply to keyboard actions, text, mouse clicks and scroll buttons. Continuous stick movement and custom commands have no repeat settings. Opening the keyboard or the Input Mode confirmation, editing bindings, disconnecting, or turning off Input Mode stops active repeats.

Bindings are saved under `%LOCALAPPDATA%\Contrax` by controller model name. Text shortcuts are stored in plain text; avoid saving secrets.

If a target window runs with higher permissions, Windows can block simulated input. **Run as admin** beside Connection guide restarts Contrax through the Windows UAC prompt. Cancelling leaves the current window open. The button is hidden when Contrax is already elevated. Some games restrict simulated input even with administrator permissions.

## Build and test

All C# and XAML sources are in `src/`. Run these commands from the project root (beside `Contrax.csproj`) with the .NET 10 SDK on Windows x64:

```powershell
dotnet run -c Release -- --test
dotnet publish -c Release -o bin\Contrax
```

The smoke test uses virtual SDL controllers and a simulated desktop output. It writes `test.log` in the working directory. Hardware vibration, wireless behavior and input delivery to other applications require manual checks.
