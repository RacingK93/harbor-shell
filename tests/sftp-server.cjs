const { Server, utils } = require(require.resolve('ssh2', { paths: [__dirname, 'D:/lab/ftp'] }));
const fs = require('node:fs/promises');
const path = require('node:path');

async function startSftp(root) {
  const status = utils.sftp.STATUS_CODE;
  const peers = new Set();
  let hostKey;
  for (let attempt = 0; attempt < 8; attempt++) {
    const candidate = utils.generateKeyPairSync('ed25519').private;
    if (!(utils.parseKey(candidate) instanceof Error)) { hostKey = candidate; break; }
  }
  if (!hostKey) throw new Error('ssh2 could not generate a valid fixture host key');
  const server = new Server({ hostKeys: [hostKey] }, client => {
    peers.add(client); client.on('close', () => peers.delete(client)); client.on('error', () => {});
    client.on('authentication', ctx => { if (ctx.method === 'password' && ctx.username === 'tester' && ctx.password === 'test-password') ctx.accept(); else ctx.reject(['password']); });
    client.on('ready', () => client.on('session', accept => {
      const session = accept(); session.on('sftp', accept => {
        const stream = accept(), handles = new Map(); let sequence = 0;
        const local = remote => {
          const normalized = path.posix.resolve('/', remote);
          return path.join(root, ...normalized.split('/').filter(Boolean));
        };
        const attrs = stat => ({ mode: stat.mode, uid: 1000, gid: 1000, size: stat.size, atime: Math.floor(stat.atimeMs / 1000), mtime: Math.floor(stat.mtimeMs / 1000) });
        const bind = (event, fn) => stream.on(event, (id, ...args) => Promise.resolve().then(() => fn(id, ...args)).catch(e => stream.status(id, e.code === 'ENOENT' ? status.NO_SUCH_FILE : e.code === 'EACCES' ? status.PERMISSION_DENIED : status.FAILURE, e.message)));
        const handle = value => { const h = Buffer.alloc(4); h.writeUInt32BE(++sequence); handles.set(h.toString('hex'), value); return h; };
        const get = h => handles.get(h.toString('hex'));
        bind('REALPATH', (id, remote) => stream.name(id, [{ filename: path.posix.resolve('/', remote), longname: '', attrs: {} }]));
        for (const event of ['STAT', 'LSTAT']) bind(event, async (id, remote) => stream.attrs(id, attrs(await fs.lstat(local(remote)))));
        bind('OPENDIR', async (id, remote) => {
          const names = await fs.readdir(local(remote));
          const entries = await Promise.all(names.map(async name => ({ filename: name, longname: name, attrs: attrs(await fs.lstat(path.join(local(remote), name))) })));
          stream.handle(id, handle({ entries }));
        });
        bind('READDIR', (id, h) => { const entry = get(h); if (!entry?.entries?.length) stream.status(id, status.EOF); else { stream.name(id, entry.entries); entry.entries = []; } });
        bind('OPEN', async (id, remote, flags) => {
          const constants = require('node:fs').constants;
          // SSH.NET uses valid SFTP flag combinations not represented by Node string aliases.
          const mode = ((flags & 3) === 3 ? constants.O_RDWR : flags & 2 ? constants.O_WRONLY : constants.O_RDONLY)
            | (flags & 4 ? constants.O_APPEND : 0) | (flags & 8 ? constants.O_CREAT : 0)
            | (flags & 16 ? constants.O_TRUNC : 0) | (flags & 32 ? constants.O_EXCL : 0);
          const fd = await fs.open(local(remote), mode); stream.handle(id, handle({ fd }));
        });
        bind('FSTAT', async (id, h) => {
          stream.attrs(id, attrs(await get(h).fd.stat()));
        });
        bind('READ', async (id, h, offset, length) => {
          const buffer = Buffer.alloc(Math.min(length, 32768)); const { bytesRead } = await get(h).fd.read(buffer, 0, buffer.length, offset);
          if (!bytesRead) stream.status(id, status.EOF); else stream.data(id, buffer.subarray(0, bytesRead));
        });
        bind('WRITE', async (id, h, offset, data) => { await get(h).fd.write(data, 0, data.length, offset); stream.status(id, status.OK); });
        bind('CLOSE', async (id, h) => { const value = get(h); await value?.fd?.close(); handles.delete(h.toString('hex')); stream.status(id, status.OK); });
        bind('MKDIR', async (id, remote) => { await fs.mkdir(local(remote)); stream.status(id, status.OK); });
        bind('RMDIR', async (id, remote) => { await fs.rmdir(local(remote)); stream.status(id, status.OK); });
        bind('REMOVE', async (id, remote) => { await fs.unlink(local(remote)); stream.status(id, status.OK); });
        bind('RENAME', async (id, from, to) => { await fs.rename(local(from), local(to)); stream.status(id, status.OK); });
        bind('EXTENDED', async (id, name, ...args) => {
          if (name !== 'posix-rename@openssh.com') return stream.status(id, status.OP_UNSUPPORTED);
          await fs.rename(local(args[0]), local(args[1])); stream.status(id, status.OK);
        });
      });
    }));
  });
  await new Promise((resolve, reject) => { server.once('error', reject); server.listen(0, '127.0.0.1', resolve); });
  return { port: server.address().port, close: async () => { for (const p of peers) p.end(); await new Promise(resolve => server.close(resolve)); } };
}
module.exports = { startSftp };
