import { test } from 'node:test';
import assert from 'node:assert/strict';
import { DatabaseSync } from 'node:sqlite';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { once } from 'node:events';
import { api, rpc, read } from './selkie.mjs';

for (const version of [4, 5, 6, 7]) test('SQLite, CLI data, MCP and REST obey project sharing on schema ' + version, async t => {
  const temp = mkdtempSync(join(tmpdir(), 'selkie-local-'));
  const file = join(temp,'sample.db');
  t.after(() => rmSync(temp, {recursive:true, force:true}));
  const db = new DatabaseSync(file);
  db.exec("PRAGMA user_version=" + version + "; CREATE TABLE Project(Id,Name,Policy); " +
    "CREATE TABLE WorkItem(Id,ProjectId,Title,Stage,Priority,Position); " +
    "INSERT INTO Project VALUES(1,'visible','{\"ExposeBoard\":true}'),(2,'private','{}'); " +
    "INSERT INTO WorkItem VALUES(1,1,'ship',4,1,1),(2,2,'hidden',1,1,2);");
  db.close();
  assert.equal(read(file,'projects').items.length,1);
  assert.equal(read(file,'tasks').items[0].stage,'Done');
  assert.equal(read(file,'tasks',1).items.length,0);
  assert.throws(() => read(file,'tasks',-1));
  assert.equal(rpc(file,{id:1,method:'tools/list'}).result.tools.length,2);
  const call = rpc(file,{id:2,method:'tools/call',params:{name:'tasks',arguments:{}}});
  assert.equal(JSON.parse(call.result.content[0].text).items.length,1);
  const token = 'sample'.repeat(8);
  const server = api(file,token).listen(0,'127.0.0.1');
  await once(server,'listening');
  try {
    const url = 'http://127.0.0.1:' + server.address().port + '/tasks';
    assert.equal((await fetch(url)).status,403);
    const headers = {authorization:'Bearer ' + token};
    assert.equal((await fetch(url,{headers,method:'POST'})).status,403);
    assert.equal((await (await fetch(url,{headers})).json()).items[0].title,'ship');
  } finally { server.close(); }
});
