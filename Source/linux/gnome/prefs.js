import Adw from 'gi://Adw';
import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import Gtk from 'gi://Gtk';

import {ExtensionPreferences} from 'resource:///org/gnome/Shell/Extensions/js/extensions/prefs.js';

import {helperPath} from './helper.js';

export default class CodexUsagePreferences extends ExtensionPreferences {
    fillPreferencesWindow(window) {
        const settings = this.getSettings();
        const page = new Adw.PreferencesPage({title: 'Codex Usage', icon_name: 'utilities-system-monitor-symbolic'});
        const group = new Adw.PreferencesGroup({title: 'Usage indicator'});
        const provider = new Adw.ComboRow({title: 'Usage source',
            model: Gtk.StringList.new(['Codex (ChatGPT)', 'Claude Code'])});
        provider.selected = settings.get_string('provider') === 'claude' ? 1 : 0;
        const demo = new Adw.SwitchRow({title: 'Demo mode', subtitle: 'Show sample quota data'});
        settings.bind('demo-mode', demo, 'active', Gio.SettingsBindFlags.DEFAULT);
        const executable = new Adw.EntryRow({title: 'Absolute Codex CLI path (optional)',
            text: settings.get_string('codex-path'), show_apply_button: true});
        executable.connect('apply', row => settings.set_string('codex-path', row.text.trim()));
        const setup = new Adw.ActionRow({title: 'Claude Code status line',
            subtitle: 'Add the copied statusLine setting to ~/.claude/settings.json.'});
        const copy = new Gtk.Button({label: 'Copy setting', valign: Gtk.Align.CENTER});
        setup.add_suffix(copy);
        setup.activatable_widget = copy;
        copy.connect('clicked', () => {
            const statusLine = {type: 'command', command: `${GLib.shell_quote(helperPath)} --record-claude-usage`};
            window.get_clipboard().set(JSON.stringify({statusLine}, null, 2));
            copy.label = 'Copied';
        });
        const updateRows = () => {
            executable.visible = provider.selected === 0;
            setup.visible = provider.selected === 1;
        };
        provider.connect('notify::selected', () => {
            settings.set_string('provider', provider.selected === 1 ? 'claude' : 'codex');
            updateRows();
        });
        updateRows();
        group.add(provider);
        group.add(demo);
        group.add(executable);
        group.add(setup);
        page.add(group);
        window.add(page);
    }
}
