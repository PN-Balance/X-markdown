import test from 'node:test';
import assert from 'node:assert/strict';
import {STARTUP_DELAY,LAUNCH_COOLDOWN,CHECK_INTERVALS,RETRY_INTERVALS,startupDelay,intervalAt,resetForVersion} from '../desktop/update-schedule.mjs';

const minute=60*1000;
const hour=60*minute;

test('startup checks after five seconds when there is no recent attempt',()=>{
  assert.equal(startupDelay(0,1000),STARTUP_DELAY);
  assert.equal(startupDelay(undefined,1000),STARTUP_DELAY);
});

test('startup checks wait out the launch cooldown',()=>{
  const now=10*hour;
  assert.equal(startupDelay(now-10*minute,now),50*minute);
  assert.equal(startupDelay(now-30*minute,now),30*minute);
  assert.equal(startupDelay(now-LAUNCH_COOLDOWN,now),STARTUP_DELAY);
  assert.equal(startupDelay(now-2*hour,now),STARTUP_DELAY);
});

test('a cooldown that ends within five seconds keeps the startup delay',()=>{
  const now=10*hour;
  assert.equal(startupDelay(now-LAUNCH_COOLDOWN+2000,now),STARTUP_DELAY);
});

test('a clock moved backwards does not block startup',()=>{
  assert.equal(startupDelay(10*hour,5*hour),STARTUP_DELAY);
});

test('successful checks back off from fifteen minutes to one day',()=>{
  assert.deepEqual(CHECK_INTERVALS,[15*minute,hour,4*hour,12*hour,24*hour]);
  assert.equal(intervalAt(0,CHECK_INTERVALS),15*minute);
  assert.equal(intervalAt(1,CHECK_INTERVALS),hour);
  assert.equal(intervalAt(4,CHECK_INTERVALS),24*hour);
  assert.equal(intervalAt(99,CHECK_INTERVALS),24*hour);
  assert.equal(intervalAt(-1,CHECK_INTERVALS),15*minute);
});

test('failed checks retry from five minutes to four hours',()=>{
  assert.deepEqual(RETRY_INTERVALS,[5*minute,15*minute,hour,4*hour]);
  assert.equal(intervalAt(0,RETRY_INTERVALS),5*minute);
  assert.equal(intervalAt(2,RETRY_INTERVALS),hour);
  assert.equal(intervalAt(99,RETRY_INTERVALS),4*hour);
});

test('upgrading to a new version resets the last check and attempt time',()=>{
  const storage={lastUpdateVersion:'1.0.5',lastUpdateCheck:'123',lastUpdateAttempt:'120',autoUpdates:'on',
    removeItem(key){delete this[key];}};
  assert.equal(resetForVersion(storage,'1.0.6'),true);
  assert.equal(storage.lastUpdateCheck,undefined);
  assert.equal(storage.lastUpdateAttempt,undefined);
  assert.equal(storage.lastUpdateVersion,'1.0.6');
  assert.equal(storage.autoUpdates,'on');
  assert.equal(startupDelay(storage.lastUpdateAttempt,1000),STARTUP_DELAY);
});

test('the same version keeps the recorded check time',()=>{
  const storage={lastUpdateVersion:'1.0.6',lastUpdateCheck:'123',lastUpdateAttempt:'120',
    removeItem(key){delete this[key];}};
  assert.equal(resetForVersion(storage,'1.0.6'),false);
  assert.equal(storage.lastUpdateCheck,'123');
  assert.equal(storage.lastUpdateAttempt,'120');
});

test('a missing version does not reset the check time',()=>{
  const storage={lastUpdateCount:1,lastUpdateCheck:'123',removeItem(key){delete this[key];}};
  assert.equal(resetForVersion(storage,''),false);
  assert.equal(storage.lastUpdateCheck,'123');
});
