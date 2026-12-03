import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {chmod, copyFile, mkdtemp, readFile, rm, stat} from 'node:fs/promises';
import {once} from 'node:events';
import {tmpdir} from 'node:os';
import {join, resolve} from 'node:path';
import {createInterface} from 'node:readline';

const helper = resolve(process.argv[2]);
const temp = await mkdtemp(join(tmpdir(), 'codex-usage-helper-test-'));
const fake = join(temp, 'fake codex.mjs');
const cache = join(temp, 'codex-usage-widget', 'usage-cache.json');
try {
    await copyFile(new URL('./fake-codex.mjs', import.meta.url), fake);
    await chmod(fake, 0o700);
    await run(fake, 'https://auth.openai.com/authorize', async (child, next) => {
        const connected = message => message.type === 'view' && message.view.connection === 'Connected';
        const windows = message => message.view.snapshot.buckets[0].windows;
        assert.deepEqual(await next(message => message.type === 'hello'), {type: 'hello', protocol: 1});
        const first = windows(await next(connected));
        assert.deepEqual(first.map(window => [window.windowDurationMins, window.remainingPercent]),
            [[300, 62.5], [10080, 84]]);
        child.stdin.write('refresh\n');
        assert.equal(windows(await next(connected))[0].remainingPercent, 61.5);
        const data = await readFile(cache, 'utf8');
        assert.match(JSON.parse(data).accountKey, /^[0-9A-F]{64}$/);
        assert.equal((await stat(cache)).mode & 0o777, 0o600);
        assert.ok(!data.includes('synthetic@example.invalid'));

        child.stdin.write('sign-in\n');
        assert.equal((await next(message => message.type === 'auth-url')).url,
            'https://auth.openai.com/authorize');
        await next(done('sign-in'));
        child.stdin.write('cancel-sign-in\n');
        await next(done('cancel-sign-in'));
        child.stdin.write('sign-out\n');
        await next(done('sign-out'));
        await assert.rejects(readFile(cache), {code: 'ENOENT'});
    });
    await run(fake, 'https://openai.com.example.invalid/', async (child, next) => {
        await next(message => message.view?.connection === 'Connected');
        child.stdin.write('sign-in\n');
        const auth = await next(message => ['auth-url', 'error'].includes(message.type));
        assert.equal(auth.type, 'error');
        assert.match(auth.message, /unexpected authentication URL/);
    });
    await run(join(temp, 'missing'), '', async (_child, next) => {
        const message = await next(value => value.view?.connection === 'Disconnected');
        assert.equal(message.view.snapshot, null);
        assert.match(message.view.detail, /executable Codex CLI/);
    });
    await run(fake, '', async (child, next) => {
        await next(message => message.view?.connection === 'Connected');
        child.stdin.write('refresh\n');
        const changed = await next(message => message.view?.connection === 'Account changed');
        assert.equal(changed.view.snapshot, null);
        const disconnected = await next(message => message.view?.connection === 'Disconnected');
        assert.equal(disconnected.view.snapshot, null);
        await assert.rejects(readFile(cache), {code: 'ENOENT'});
    }, 'switch');
    await run(fake, '', async (_child, next) => {
        await next(message => message.view?.connection === 'Connected');
    }, 'server-request');
    await run(fake, '', async (child, next) => {
        await next(message => message.type === 'hello');
        const pidPath = join(temp, 'codex-usage-widget', 'fake-pid');
        let pid;
        for (let i = 0; i < 100 && !pid; i++) {
            pid = await readFile(pidPath, 'utf8').then(Number, () => undefined);
            if (!pid)
                await new Promise(resolve => setTimeout(resolve, 25));
        }
        assert.ok(pid, 'Fake server started and is waiting indefinitely');
        const shutdown = once(child, 'exit');
        const start = Date.now();
        child.stdin.end();
        await shutdown;
        assert.ok(Date.now() - start < 2000, 'EOF cancels an in-flight RPC');
        assert.throws(() => process.kill(pid, 0), {code: 'ESRCH'});
    }, 'hang');
    const claudeCache = join(temp, 'codex-usage-widget', 'claude-usage-cache.json');
    await runHelper(['--claude'], {}, async (child, next) => {
        const waiting = await next(message => message.type === 'view');
        assert.equal(waiting.view.connection, 'Waiting for Claude Code');
        assert.equal(waiting.view.snapshot, null);
        await assert.rejects(stat(claudeCache), {code: 'ENOENT'});

        const now = Math.floor(Date.now() / 1000);
        await recordClaude({session_id: 'example-private-session', rate_limits: {
            five_hour: {used_percentage: 28.5, resets_at: now + 3600},
            seven_day: {used_percentage: 100, resets_at: now + 86400},
            spend_limit: {used_percentage: 12},
        }});
        const cached = await readFile(claudeCache, 'utf8');
        assert.ok(!cached.includes('example-private-session'));
        assert.ok(!cached.includes('spend_limit'));
        assert.equal((await stat(claudeCache)).mode & 0o777, 0o600);

        // The desktop receives an update automatically after the status line runs.
        const {view} = await next(message => message.view?.snapshot);
        const [bucket] = view.snapshot.buckets;
        assert.equal(bucket.id, 'claude');
        assert.deepEqual(bucket.windows.map(w => [w.windowDurationMins, w.remainingPercent, w.resetsAt]),
            [[300, 71.5, now + 3600], [10080, 0, now + 86400]]);

        // A new session starts without rate limits. It should keep the previous report.
        await recordClaude({});
        assert.equal(await readFile(claudeCache, 'utf8'), cached);

        await recordClaude({rate_limits: {seven_day: {used_percentage: 16, resets_at: now + 86400}}});
        child.stdin.write('refresh\n');
        const update = await next(message => message.view?.snapshot?.buckets[0].windows.length === 1);
        assert.equal(update.view.snapshot.buckets[0].windows[0].remainingPercent, 84);

        child.stdin.write('sign-out\n');
        await next(message => message.type === 'error');
    });
    console.log('Linux helper checks passed');
} finally {
    await rm(temp, {recursive: true});
}

function done(command) {
    return message => message.type === 'action-done' && message.command === command;
}

async function recordClaude(payload) {
    const child = spawn(helper, ['--record-claude-usage'], {
        env: {...process.env, XDG_CACHE_HOME: temp},
        stdio: ['pipe', 'ignore', 'inherit'],
    });
    const exited = once(child, 'exit');
    child.stdin.end(JSON.stringify(payload));
    assert.deepEqual(await exited, [0, null], 'Record CLI status-line payload');
}

function run(executable, authUrl, verify, mode = '') {
    return runHelper(['--codex', executable], {FAKE_AUTH_URL: authUrl, FAKE_MODE: mode}, verify);
}

async function runHelper(args, env, verify) {
    const child = spawn(helper, args, {
        env: {...process.env, XDG_CACHE_HOME: temp, ...env},
        stdio: ['pipe', 'pipe', 'inherit'],
    });
    const exited = once(child, 'exit');
    const lines = createInterface({input: child.stdout})[Symbol.asyncIterator]();
    const deadline = setTimeout(() => child.kill(), 10_000);
    try {
        await verify(child, async predicate => {
            while (true) {
                const {value, done: ended} = await lines.next();
                assert.ok(!ended, 'Helper closed before the expected message');
                const message = JSON.parse(value);
                if (predicate(message))
                    return message;
            }
        });
        child.stdin.end();
        assert.deepEqual(await exited, [0, null], 'Helper shuts down cleanly on EOF');
    } finally {
        clearTimeout(deadline);
        child.kill();
        await exited;
    }
}
