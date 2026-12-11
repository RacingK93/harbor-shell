// Development fixture only. The distributed application has no Node.js dependency.
const { Server, utils } = require(require.resolve('ssh2', { paths: [__dirname, 'D:/lab/ftp'] }));
const { startSftp } = require('./sftp-server.cjs');
const fs = require('node:fs/promises');
const os = require('node:os');
const path = require('node:path');
const { createHash } = require('node:crypto');
const { spawn } = require('node:child_process');

async function main() {
  const root = await fs.mkdtemp(path.join(os.tmpdir(), 'harbor-shell-protocol-'));
  // Validate generated fixtures up front; ssh2 1.17 can sporadically emit a key its own parser rejects.
  function generatedKey(options = {}) {
    for (let attempt = 0; attempt < 8; attempt++) {
      const key = utils.generateKeyPairSync('ed25519', options);
      if (!(utils.parseKey(key.private, options.passphrase) instanceof Error)) return key;
    }
    throw new Error('ssh2 could not generate a valid fixture key');
  }
  const host = generatedKey();
  const user = generatedKey({ passphrase: 'test-passphrase', cipher: 'aes256-cbc' });
  const parsed = utils.parseKey(user.public);
  const peers = new Set(); let sftp;
  const server = new Server({ hostKeys: [host.private] }, client => {
    peers.add(client); client.on('close', () => peers.delete(client)); client.on('error', () => {});
    client.on('authentication', ctx => {
      if (ctx.username !== 'tester') return ctx.reject();
      if (ctx.method === 'password' && ctx.password === 'test-password') return ctx.accept();
      if (ctx.method === 'publickey' && ctx.key.data.equals(parsed.getPublicSSH()) && (!ctx.signature || parsed.verify(ctx.blob, ctx.signature, ctx.hashAlgo))) return ctx.accept();
      ctx.reject(['password', 'publickey']);
    });
    client.on('ready', () => client.on('session', accept => {
      const session = accept(); let shell;
      session.on('pty', accept => accept());
      session.on('window-change', (accept, reject, info) => { accept?.(); shell?.write(`\r\nSIZE:${info.cols}x${info.rows}\r\n`); });
      session.on('shell', accept => {
        shell = accept(); shell.write('tester@fixture:~$ '); let command = '';
        shell.on('data', buffer => {
          for (const ch of buffer.toString('utf8')) {
            if (ch === '\x03') { command = ''; shell.write('\r\nINTERRUPTED\r\ntester@fixture:~$ '); }
            else if (ch === '\r' || ch === '\n') {
              shell.write('\r\n'); const cmd = command.trim(); command = '';
              if (cmd === 'exit') { shell.exit(0); shell.end(); return; }
              if (cmd === 'unicode') {
                const bytes = Buffer.from('中文🚀\r\ntester@fixture:~$ ');
                shell.write(bytes.subarray(0, 1));
                setTimeout(() => shell.write(bytes.subarray(1, 7)), 30);
                setTimeout(() => shell.write(bytes.subarray(7)), 60);
              } else shell.write((cmd === 'whoami' ? 'AUTH:tester' : `COMMAND:${cmd}`) + '\r\ntester@fixture:~$ ');
            } else { command += ch; shell.write(ch); }
          }
        });
      });
    }));
  });
  try {
    await new Promise((resolve, reject) => { server.once('error', reject); server.listen(0, '127.0.0.1', resolve); });
    const remote = path.join(root, 'remote'); await fs.mkdir(remote); await fs.writeFile(path.join(remote, 'welcome.txt'), 'fixture');
    sftp = await startSftp(remote);
    const keyPath = path.join(root, 'user-key'); await fs.writeFile(keyPath, user.private);
    const configPath = path.join(root, 'config.json');
    await fs.writeFile(configPath, JSON.stringify({ root, port: server.address().port, sftpPort: sftp.port, keyPath,
      fingerprint: 'SHA256:' + createHash('sha256').update(utils.parseKey(host.public).getPublicSSH()).digest('base64').replace(/=+$/, '') }));
    const localSdk = 'D:/lab/ftp/.tools/dotnet/dotnet.exe';
    const sdk = process.env.HARBOR_SHELL_DOTNET || (await fs.access(localSdk).then(() => localSdk, () => 'dotnet'));
    const code = await new Promise((resolve, reject) => {
      const child = spawn(sdk, ['run', '--project', 'tests/HarborShell.Tests', '-c', 'Release', '--', '--integration', configPath], { cwd: path.resolve(__dirname, '..'), stdio: 'inherit', windowsHide: true });
      const timeout = setTimeout(() => { child.kill(); reject(new Error('Protocol checks timed out')); }, 90000);
      child.on('error', reject); child.on('exit', code => { clearTimeout(timeout); resolve(code ?? 1); });
    });
    process.exitCode = code;
  } finally {
    for (const peer of peers) peer.destroy();
    await new Promise(resolve => server.close(resolve));
    if (sftp) await sftp.close();
    await fs.rm(root, { recursive: true, force: true });
  }
}
main().catch(error => { console.error(error); process.exitCode = 1; });
