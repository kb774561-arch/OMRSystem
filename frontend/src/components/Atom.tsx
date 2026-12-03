import { useRef } from 'react';
import { Canvas, useFrame } from '@react-three/fiber';
import type { Group } from 'three';

/** A small atom: one nucleus, three orbits. Kept light: few triangles, no shadows, capped pixel ratio. */
function Model({ still }: { still: boolean }) {
  const root = useRef<Group>(null), orbits = useRef<(Group | null)[]>([]);
  useFrame((_, dt) => {
    if (still) return;
    const d = Math.min(dt, 0.05);
    if (root.current) root.current.rotation.y += d * 0.25;
    orbits.current.forEach((o, i) => { if (o) o.rotation.z += d * (0.9 + i * 0.35); });
  });
  return (
    <group ref={root}>
      {[[0, 0, 0], [0.22, 0.12, 0.1], [-0.2, 0.1, -0.12], [0.02, -0.22, 0.14]].map((p, i) => <mesh key={i} position={p as [number, number, number]}><sphereGeometry args={[0.24, 18, 18]} /><meshStandardMaterial color={i % 2 ? '#C84646' : '#42A5F5'} roughness={0.35} /></mesh>)}
      {[0, Math.PI / 3, -Math.PI / 3].map((tilt, i) => (
        <group key={i} rotation={[Math.PI / 2.4, tilt, 0]}>
          <mesh><torusGeometry args={[1.7, 0.012, 6, 72]} /><meshBasicMaterial color="#9fd0fb" transparent opacity={0.75} /></mesh>
          <group ref={(g) => { orbits.current[i] = g; }} rotation={[0, 0, i * 2]}><mesh position={[1.7, 0, 0]}><sphereGeometry args={[0.1, 14, 14]} /><meshStandardMaterial color="#ffffff" emissive="#42A5F5" emissiveIntensity={0.6} /></mesh></group>
        </group>
      ))}
    </group>
  );
}
/** Without a graphics chip the browser would draw 3D on the processor and slow the whole computer, so the model is left out. */
function hasGpu(): boolean {
  try {
    const gl = document.createElement('canvas').getContext('webgl');
    if (!gl) return false;
    const info = gl.getExtension('WEBGL_debug_renderer_info');
    const name = info ? String(gl.getParameter(info.UNMASKED_RENDERER_WEBGL)) : '';
    gl.getExtension('WEBGL_lose_context')?.loseContext();
    return !/swiftshader|llvmpipe|software|basic render/i.test(name);
  } catch { return false; }
}
const GPU = hasGpu();
export default function Atom() {
  if (!GPU) return null;
  const still = matchMedia('(prefers-reduced-motion: reduce)').matches;
  return (
    <Canvas dpr={[1, 1.5]} camera={{ position: [0, 0, 4.6], fov: 45 }} frameloop={still ? 'demand' : 'always'} gl={{ antialias: true, alpha: true, powerPreference: 'low-power' }} aria-hidden>
      <ambientLight intensity={1.1} /><directionalLight position={[3, 4, 5]} intensity={1.6} /><Model still={still} />
    </Canvas>
  );
}
