const fs = require('fs');
const path = require('path');
const { SpriteAnimationController } = require('../src/animation-controller');
const { decodePNG } = require('../src/extractor');

function assert(cond, msg) {
  if (!cond) {
    console.error(`❌ FAILED: ${msg}`);
    process.exit(1);
  } else {
    console.log(`✅ PASSED: ${msg}`);
  }
}

console.log('================================================================');
console.log('  RUNNING VERIFICATION SUITE: MULTI-CHARACTER & SWORD POWER');
console.log('================================================================\n');

// 1. Verify animation-config.json exists and supports both characters
const configPath = path.resolve(__dirname, '../animation-config.json');
assert(fs.existsSync(configPath), 'animation-config.json exists on disk');

const config = JSON.parse(fs.readFileSync(configPath, 'utf8'));
assert(config.characters !== undefined, 'Multi-character architecture present');
assert(config.characters['hooded-blade'] !== undefined, 'Hooded Blade character exists');
assert(config.characters['robot'] !== undefined, 'Robot character exists');

// 2. Verify Hooded Blade animations & Sword Power
console.log('\n--- Checking Hooded Blade & Sword Power ---');
const blade = config.characters['hooded-blade'];
assert(blade.animations.idle.totalFrames === 32, 'Hooded Blade idle has 32 frames');
assert(blade.animations.run.totalFrames === 24, 'Hooded Blade run has 24 frames');
assert(blade.animations.attack.totalFrames === 32, 'Hooded Blade attack has 32 frames');
assert(blade.animations['sword-power'] !== undefined, 'Sword Power animation exists');
assert(blade.animations['sword-power'].totalFrames === 32, 'Sword Power has 32 frames');
assert(blade.animations['sword-power'].nextAnimation === 'idle', 'Sword Power smoothly transitions to idle');
assert(blade.animations.jump.totalFrames === 7, 'Hooded Blade jump has 7 frames');

// 3. Verify Extracted Frames preserve 32-bit RGBA Transparency & Sword Power FX
console.log('\n--- Checking Sword Power Frames & Transparency ---');
const swordPowerFrame16Path = path.resolve(__dirname, '../extracted_frames/hooded-blade/sword-power/frame_016.png');
assert(fs.existsSync(swordPowerFrame16Path), 'Sword Power frame 16 exists');

const frame16 = decodePNG(swordPowerFrame16Path);
assert(frame16.width === 512 && frame16.height === 512, 'Hooded blade frame is 512x512');

// Verify corner pixel is transparent
assert(frame16.pixels[3] === 0, 'Frame corner is 100% transparent (no black rectangle)');

// Verify glowing energy crescent pixels exist in frame 16 (during the slash strike)
let energyPixels = 0;
for (let i = 0; i < frame16.pixels.length; i += 4) {
  const r = frame16.pixels[i];
  const g = frame16.pixels[i+1];
  const b = frame16.pixels[i+2];
  const a = frame16.pixels[i+3];
  if (a > 100 && g > 180 && (g > r || b > 100)) {
    energyPixels++;
  }
}
assert(energyPixels > 1000, `Sword Power frame 16 contains radiant emerald/cyan energy blade particles (${energyPixels} pixels)`);

// 4. Verify Animation Controller & Smooth Transitions
console.log('\n--- Checking Controller State Transitions ---');
const controller = new SpriteAnimationController(blade);
assert(controller.getAnimationNames().includes('sword-power'), 'Controller loaded Sword Power');

let transitionedBackToIdle = false;
controller.on('transition', e => {
  if (e.from === 'sword-power' && e.to === 'idle') {
    transitionedBackToIdle = true;
  }
});

controller.play('sword-power', { fps: 60 });
while (controller.currentAnimation.name === 'sword-power') {
  controller.advanceFrame();
}
assert(transitionedBackToIdle, 'Sword Power smoothly transitions back to idle');
assert(controller.currentAnimation.name === 'idle', 'Controller landed in idle state');

// 5. Verify Robot Character Backwards Compatibility
console.log('\n--- Checking Robot Character Compatibility ---');
const robot = config.characters['robot'];
assert(robot.animations.idle.totalFrames === 35, 'Robot idle has 35 frames');
assert(robot.animations.kick.totalFrames === 31, 'Robot kick has 31 frames');
assert(robot.animations.punch.totalFrames === 36, 'Robot punch has 36 frames');
assert(robot.animations.run.totalFrames === 16, 'Robot run has 16 frames');

// 6. Verify Lantern Samurai
console.log('\n--- Checking Lantern Samurai Character ---');
assert(config.characters['lantern-samurai'] !== undefined, 'Lantern Samurai exists');
const samurai = config.characters['lantern-samurai'];
assert(samurai.animations.idle.totalFrames === 12, 'Lantern Samurai idle has 12 frames');
assert(samurai.animations.walk.totalFrames === 8, 'Lantern Samurai walk has 8 frames');
assert(samurai.animations.iaijutsu.totalFrames === 10, 'Lantern Samurai iaijutsu has 10 frames');
assert(samurai.animations.parry.totalFrames === 6, 'Lantern Samurai parry has 6 frames');
assert(samurai.animations.death.totalFrames === 10, 'Lantern Samurai death has 10 frames');
assert(samurai.locomotionAnimation === 'walk', 'Lantern Samurai locomotion is walk');
assert(samurai.primaryAction === 'iaijutsu', 'Lantern Samurai primary action is iaijutsu');

const samuraiController = new SpriteAnimationController(samurai);
let samuraiTransitioned = false;
samuraiController.on('transition', e => {
  if (e.from === 'iaijutsu' && e.to === 'idle') samuraiTransitioned = true;
});
samuraiController.play('iaijutsu', { fps: 60 });
while (samuraiController.currentAnimation.name === 'iaijutsu') {
  samuraiController.advanceFrame();
}
assert(samuraiTransitioned, 'Lantern Samurai iaijutsu smoothly transitions back to idle');

// 7. Verify Mech Bot
console.log('\n--- Checking Mech Bot Character ---');
assert(config.characters['mech-bot'] !== undefined, 'Mech Bot exists');
const mech = config.characters['mech-bot'];
assert(mech.animations.idle.totalFrames === 10, 'Mech Bot idle has 10 frames');
assert(mech.animations.march.totalFrames === 8, 'Mech Bot march has 8 frames');
assert(mech.animations.laser.totalFrames === 10, 'Mech Bot laser has 10 frames');
assert(mech.animations.overheat.totalFrames === 8, 'Mech Bot overheat has 8 frames');
assert(mech.animations.shutdown.totalFrames >= 10, 'Mech Bot shutdown has 10+ frames');
assert(mech.locomotionAnimation === 'march', 'Mech Bot locomotion is march');
assert(mech.primaryAction === 'laser', 'Mech Bot primary action is laser');

const mechController = new SpriteAnimationController(mech);
let mechTransitioned = false;
mechController.on('transition', e => {
  if (e.from === 'laser' && e.to === 'idle') mechTransitioned = true;
});
mechController.play('laser', { fps: 60 });
while (mechController.currentAnimation.name === 'laser') {
  mechController.advanceFrame();
}
assert(mechTransitioned, 'Mech Bot laser smoothly transitions back to idle');

// 8. Verify Moss Knight
console.log('\n--- Checking Moss Knight Character ---');
assert(config.characters['moss-knight'] !== undefined, 'Moss Knight exists');
const moss = config.characters['moss-knight'];
assert(moss.animations.idle.totalFrames === 16, 'Moss Knight idle has 16 frames');
assert(moss.animations.walk.totalFrames === 8, 'Moss Knight walk has 8 frames');
assert(moss.animations.attack.totalFrames === 8, 'Moss Knight attack has 8 frames');
assert(moss.animations.jump.totalFrames === 8, 'Moss Knight jump has 8 frames');
assert(moss.animations.roll.totalFrames === 8, 'Moss Knight roll has 8 frames');
assert(moss.animations.hurt.totalFrames === 16, 'Moss Knight hurt has 16 frames');
assert(moss.animations.death.totalFrames === 26, 'Moss Knight death has 26 frames');
assert(moss.locomotionAnimation === 'walk', 'Moss Knight locomotion is walk');
assert(moss.primaryAction === 'attack', 'Moss Knight primary action is attack');

const mossController = new SpriteAnimationController(moss);
let mossTransitioned = false;
mossController.on('transition', e => {
  if (e.from === 'attack' && e.to === 'idle') mossTransitioned = true;
});
mossController.play('attack', { fps: 60 });
while (mossController.currentAnimation.name === 'attack') {
  mossController.advanceFrame();
}
assert(mossTransitioned, 'Moss Knight attack smoothly transitions back to idle');

// 9. Verify Cyberpunk Ninja
console.log('\n--- Checking Cyberpunk Ninja Character ---');
assert(config.characters['cyberpunk-ninja'] !== undefined, 'Cyberpunk Ninja exists');
const ninja = config.characters['cyberpunk-ninja'];
assert(ninja.animations.idle.totalFrames === 12, 'Cyberpunk Ninja idle has 12 frames');
assert(ninja.animations.run.totalFrames === 8, 'Cyberpunk Ninja run has 8 frames');
assert(ninja.animations.slash.totalFrames === 10, 'Cyberpunk Ninja slash has 10 frames');
assert(ninja.animations.jump.totalFrames === 8, 'Cyberpunk Ninja jump has 8 frames');
assert(ninja.animations.hurt.totalFrames === 6, 'Cyberpunk Ninja hurt has 6 frames');
assert(ninja.animations.death.totalFrames === 10, 'Cyberpunk Ninja death has 10 frames');
assert(ninja.locomotionAnimation === 'run', 'Cyberpunk Ninja locomotion is run');
assert(ninja.primaryAction === 'slash', 'Cyberpunk Ninja primary action is slash');

const ninjaController = new SpriteAnimationController(ninja);
let ninjaTransitioned = false;
ninjaController.on('transition', e => {
  if (e.from === 'slash' && e.to === 'idle') ninjaTransitioned = true;
});
ninjaController.play('slash', { fps: 60 });
while (ninjaController.currentAnimation.name === 'slash') {
  ninjaController.advanceFrame();
}
assert(ninjaTransitioned, 'Cyberpunk Ninja slash smoothly transitions back to idle');

console.log('\n================================================================');
console.log('  🎉 ALL 6-CHARACTER VERIFICATION TESTS PASSED SUCCESSFULLY!');
console.log('================================================================\n');

process.exit(0);
