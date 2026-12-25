export const STARTUP_DELAY=5000;
export const LAUNCH_COOLDOWN=60*60*1000;
export const CHECK_INTERVALS=Object.freeze([
  15*60*1000,60*60*1000,4*60*60*1000,12*60*60*1000,24*60*60*1000
]);
export const RETRY_INTERVALS=Object.freeze([
  5*60*1000,15*60*1000,60*60*1000,4*60*60*1000
]);

export function startupDelay(lastAttempt,now){
  const attempt=Number(lastAttempt)||0;
  const elapsed=now-attempt;
  if(!attempt || elapsed<0 || elapsed>=LAUNCH_COOLDOWN)return STARTUP_DELAY;
  return Math.max(STARTUP_DELAY,LAUNCH_COOLDOWN-elapsed);
}

export function intervalAt(index,intervals){
  return intervals[Math.min(Math.max(0,Math.floor(index)),intervals.length-1)];
}

export function resetForVersion(storage,version){
  if(!version || storage.lastUpdateVersion===version)return false;
  storage.removeItem('lastUpdateCheck');
  storage.removeItem('lastUpdateAttempt');
  storage.lastUpdateVersion=version;
  return true;
}
