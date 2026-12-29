"""Turns the rigged character from Meshy into this study's assets (standard library only).

    python3 Tools/convert_character.py <Tools/Source folder> <Assets/Models folder> <Study 1's Assets/Models folder>
    python3 Tools/convert_character.py strip <animated .glb from Meshy> <Tools/Source/clips/name.glb>

The first writes, with clips from Study 1's man.glb and man_anims.glb:
  duelist.glb        the skinned mesh, without its picture
  duelist_skin.png   the base color; alpha is 0 where the visor glows
  duelist_anims.glb  the man's idle and run on the duelist's skeleton, Meshy's clips, and closed fists

The second keeps only the skeleton and its motion of a downloaded clip, which is 1% of the file.

Both skeletons use Mixamo's bone names, but their bind poses differ, so clips can't be copied as they are:
each bone takes over how far the man's bone has turned from its bind pose, in model space.
"""
import json, math, struct, sys, zlib
from pathlib import Path

PREFIX = 'mixamorig:'
FORMATS = {5121: ('B', 1), 5123: ('H', 2), 5125: ('I', 4), 5126: ('f', 4)}
WIDTHS = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}

# ---------------------------------------------------------------- glb

def load(path):
    data = Path(path).read_bytes()
    size = struct.unpack_from('<I', data, 12)[0]
    return json.loads(data[20:20 + size]), data[28 + size:]

def read(gltf, blob, index):
    accessor = gltf['accessors'][index]
    view = gltf['bufferViews'][accessor['bufferView']]
    code, size = FORMATS[accessor['componentType']]
    width = WIDTHS[accessor['type']]
    start = view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
    stride = view.get('byteStride', size * width)
    return [struct.unpack_from('<' + code * width, blob, start + i * stride) for i in range(accessor['count'])]

class Writer:
    """A glb being put together, buffer view by buffer view."""
    def __init__(self, gltf):
        self.gltf, self.blob = gltf, bytearray()
        gltf['bufferViews'], gltf['accessors'] = [], []

    def add(self, rows, component, kind, bounds=False, target=None):
        code, _ = FORMATS[component]
        while len(self.blob) % 4:
            self.blob.append(0)
        start = len(self.blob)
        for row in rows:
            self.blob += struct.pack('<' + code * len(row), *row)
        view = {'buffer': 0, 'byteOffset': start, 'byteLength': len(self.blob) - start}
        if target:
            view['target'] = target
        self.gltf['bufferViews'].append(view)
        accessor = {'bufferView': len(self.gltf['bufferViews']) - 1, 'componentType': component, 'count': len(rows), 'type': kind}
        if bounds:
            packed = [struct.unpack('<' + 'f' * len(r), struct.pack('<' + 'f' * len(r), *r)) for r in rows] if component == 5126 else rows
            accessor['min'] = [min(c) for c in zip(*packed)]
            accessor['max'] = [max(c) for c in zip(*packed)]
        self.gltf['accessors'].append(accessor)
        return len(self.gltf['accessors']) - 1

    def save(self, path):
        while len(self.blob) % 4:
            self.blob.append(0)
        self.gltf['buffers'] = [{'byteLength': len(self.blob)}]
        text = json.dumps(self.gltf, separators=(',', ':')).encode()
        text += b' ' * (-len(text) % 4)
        total = 28 + len(text) + len(self.blob)
        Path(path).write_bytes(struct.pack('<4sII', b'glTF', 2, total) + struct.pack('<I4s', len(text), b'JSON') + text
                               + struct.pack('<I4s', len(self.blob), b'BIN\0') + self.blob)

# ---------------------------------------------------------------- vectors and quaternions (x, y, z, w)

def dot(a, b): return sum(x * y for x, y in zip(a, b))
def sub(a, b): return [x - y for x, y in zip(a, b)]
def cross(a, b): return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
def unit(a):
    length = math.sqrt(dot(a, a))
    return [x / length for x in a]
def mul(a, b):
    (ax, ay, az, aw), (bx, by, bz, bw) = a, b
    return [aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz]
def inverse(q): return [-q[0], -q[1], -q[2], q[3]]
def about(axis, angle):
    s = math.sin(angle / 2)
    return [axis[0] * s, axis[1] * s, axis[2] * s, math.cos(angle / 2)]
def between(a, b):
    a, b = unit(a), unit(b)
    return unit(cross(a, b) + [1 + dot(a, b)])

def bind_pose(gltf, blob):
    """Each bone's position and rotation in model space when the mesh was bound, from the inverse bind matrices."""
    skin = gltf['skins'][0]
    pose = {}
    for joint, m in zip(skin['joints'], read(gltf, blob, skin['inverseBindMatrices'])):
        # Column major; the inverse of a rotation is its transpose.
        r = [[m[row * 4 + column] for column in range(3)] for row in range(3)]
        at = [-sum(r[i][k] * m[12 + k] for k in range(3)) for i in range(3)]
        w = math.sqrt(max(0, 1 + r[0][0] + r[1][1] + r[2][2])) / 2
        if w > 0.1:
            q = [(r[2][1] - r[1][2]) / (4 * w), (r[0][2] - r[2][0]) / (4 * w), (r[1][0] - r[0][1]) / (4 * w), w]
        else:
            i = max(range(3), key=lambda k: r[k][k])
            j, k = (i + 1) % 3, (i + 2) % 3
            s = math.sqrt(1 + r[i][i] - r[j][j] - r[k][k]) * 2
            q = [0, 0, 0, (r[k][j] - r[j][k]) / s]
            q[i], q[j], q[k] = s / 4, (r[j][i] + r[i][j]) / s, (r[k][i] + r[i][k]) / s
        pose[gltf['nodes'][joint]['name'].removeprefix(PREFIX)] = (at, unit(q))
    return pose

def parents(gltf):
    names = {i: gltf['nodes'][i]['name'].removeprefix(PREFIX) for i in gltf['skins'][0]['joints']}
    return {names[c]: names[i] for i in names for c in gltf['nodes'][i].get('children', []) if c in names}

# ---------------------------------------------------------------- the clips

LIMBS = {f'{side}{bone}': f'{side}{child}' for side in ('Left', 'Right')
         for bone, child in (('Arm', 'ForeArm'), ('ForeArm', 'Hand'), ('UpLeg', 'Leg'), ('Leg', 'Foot'))}

def retarget(man, man_blob, duelist, duelist_blob, writer, clip):
    source_bind, bind = bind_pose(man, man_blob), bind_pose(duelist, duelist_blob)
    source_parent, parent = parents(man), parents(duelist)
    source_order = [man['nodes'][i]['name'].removeprefix(PREFIX) for i in man['skins'][0]['joints']]
    order = [duelist['nodes'][i]['name'].removeprefix(PREFIX) for i in duelist['skins'][0]['joints']]
    rest = {man['nodes'][i]['name'].removeprefix(PREFIX): man['nodes'][i].get('rotation', [0, 0, 0, 1]) for i in man['skins'][0]['joints']}

    # The man was bound with his arms lowered: a limb's own direction is brought into line with his first.
    aligned = {}
    for name in order:
        if name not in source_bind:
            continue
        q = bind[name][1]
        child = LIMBS.get(name, name.replace('Hand', 'HandIndex1') if name.endswith('Hand') else None)
        if child:
            q = mul(between(sub(bind[child][0], bind[name][0]), sub(source_bind[child][0], source_bind[name][0])), q)
        aligned[name] = mul(inverse(source_bind[name][1]), q)

    animation = next(a for a in man['animations'] if a['name'] == clip)
    tracks, times = {}, []
    for channel in animation['channels']:
        sampler = animation['samplers'][channel['sampler']]
        name = man['nodes'][channel['target']['node']]['name'].removeprefix(PREFIX)
        tracks[name, channel['target']['path']] = read(man, man_blob, sampler['output'])
        keys = [t[0] for t in read(man, man_blob, sampler['input'])]
        times = keys if len(keys) > len(times) else times

    moved = [name for name in order if name in source_bind and 'Thumb' not in name and 'Index' not in name]
    rotations, hips = {name: [] for name in moved}, []
    scale = bind['Hips'][0][1] / source_bind['Hips'][0][1]
    for k in range(len(times)):
        def key(name, path, default):
            track = tracks.get((name, path))
            return track[min(k, len(track) - 1)] if track else default
        turned = {}
        for name in source_order:
            local = list(key(name, 'rotation', rest[name]))
            turned[name] = mul(turned[source_parent[name]], local) if name in source_parent else local
        world = {name: mul(turned[name], aligned[name]) for name in moved}
        for name in moved:
            local = unit(mul(inverse(world[parent[name]]), world[name]) if name in parent else world[name])
            if rotations[name] and dot(local, rotations[name][-1]) < 0:
                local = [-x for x in local]   # the same rotation, the short way round from the last key
            rotations[name].append(local)
        at = key('Hips', 'translation', source_bind['Hips'][0])
        hips.append([(a - s) * scale + b for a, s, b in zip(at, source_bind['Hips'][0], bind['Hips'][0])])
    write_clip(writer, duelist, clip, times, rotations, hips)

def other_side(name):
    return name.replace('Left', 'Right') if name.startswith('Left') else name.replace('Right', 'Left')

def copy_clip(source, duelist, blob, writer, name, in_place=False, mirrored=False):
    """
    A Meshy clip, made for this very skeleton. Left out: the scales, which never change, and the fingers,
    which are the game's to close. Mirrored, left and right change places: each bone takes over how far its
    counterpart has turned from the bind pose, seen in a mirror.
    """
    gltf, clip_blob = load(source)
    animation, nodes = gltf['animations'][0], gltf['nodes']
    bind, parent = bind_pose(duelist, blob), parents(duelist)
    tracks, times = {}, []
    for channel in animation['channels']:
        sampler = animation['samplers'][channel['sampler']]
        keys = [t[0] for t in read(gltf, clip_blob, sampler['input'])]
        tracks[nodes[channel['target']['node']]['name'].removeprefix(PREFIX), channel['target']['path']] = read(gltf, clip_blob, sampler['output'])
        assert not times or len(keys) in (1, len(times)), 'tracks with keys of their own'
        times = keys if len(keys) > len(times) else times
    order = [duelist['nodes'][i]['name'].removeprefix(PREFIX) for i in duelist['skins'][0]['joints']]
    moved = [bone for bone in order if (bone, 'rotation') in tracks and not any(f in bone for f in ('Thumb', 'Index', 'Middle', 'Ring', 'Pinky'))]
    def key(bone, path, k):
        track = tracks[bone, path]
        return list(track[min(k, len(track) - 1)])

    rotations, hips = {bone: [] for bone in moved}, []
    for k in range(len(times)):
        local = {bone: key(bone, 'rotation', k) for bone in moved}
        at = key('Hips', 'translation', k)
        if mirrored:
            world = {}
            for bone in moved:
                world[bone] = mul(world[parent[bone]], local[bone]) if bone in parent else local[bone]
            seen = {}
            for bone in moved:
                x, y, z, w = mul(world[other_side(bone)], inverse(bind[other_side(bone)][1]))
                seen[bone] = mul([x, -y, -z, w], bind[bone][1])
            local = {bone: mul(inverse(seen[parent[bone]]), seen[bone]) if bone in parent else seen[bone] for bone in moved}
            at[0] = -at[0]
        for bone in moved:
            q = unit(local[bone])
            if rotations[bone] and dot(q, rotations[bone][-1]) < 0:
                q = [-x for x in q]
            rotations[bone].append(q)
        # In place: the game moves the fighter, so the clip only lifts and lowers it.
        hips.append([bind['Hips'][0][0], at[1], bind['Hips'][0][2]] if in_place else at)
    write_clip(writer, duelist, name, times, rotations, hips)

def strip(source, target):
    gltf, blob = load(source)
    kept = {key: gltf[key] for key in ('asset', 'scene', 'scenes', 'nodes', 'skins') if key in gltf}
    writer = Writer(kept)
    for skin in kept['skins']:
        skin['inverseBindMatrices'] = writer.add(read(gltf, blob, skin['inverseBindMatrices']), 5126, 'MAT4')
    for node in kept['nodes']:
        node.pop('mesh', None), node.pop('skin', None)
    animation, copies = gltf['animations'][0], {}
    def copy(index):
        if index not in copies:
            kind = gltf['accessors'][index]['type']
            copies[index] = writer.add(read(gltf, blob, index), 5126, kind, bounds=kind == 'SCALAR')
        return copies[index]
    channels = [c for c in animation['channels'] if c['target']['path'] != 'scale']
    samplers = [animation['samplers'][c['sampler']] for c in channels]
    kept['animations'] = [{'name': animation['name'], 'channels': [c | {'sampler': i} for i, c in enumerate(channels)],
                           'samplers': [s | {'input': copy(s['input']), 'output': copy(s['output'])} for s in samplers]}]
    writer.save(target)

def fist(duelist, blob, writer, side):
    """Every finger curled round a grip, from the bind pose: palm down, so they close downward."""
    bind, parent = bind_pose(duelist, blob), parents(duelist)
    across = unit(sub(bind[f'{side}HandPinky1'][0], bind[f'{side}HandIndex1'][0]))
    rotations, world = {}, {f'{side}Hand': bind[f'{side}Hand'][1]}
    for finger, bends in (('Index', (62, 92, 58)), ('Middle', (68, 95, 60)), ('Ring', (72, 95, 60)), ('Pinky', (76, 92, 60)), ('Thumb', (32, 42, 48))):
        joints = [f'{side}Hand{finger}{i}' for i in (1, 2, 3)]
        along = unit(sub(bind[joints[1]][0], bind[joints[0]][0]))
        toward = [0, -1, 0] if finger != 'Thumb' else unit([across[0] * 0.8, -0.7, across[2] * 0.8])
        axis, total = unit(cross(along, toward)), 0
        for joint, bend in zip(joints, bends):
            total += math.radians(bend)
            world[joint] = mul(about(axis, total), bind[joint][1])
            rotations[joint] = [unit(mul(inverse(world[parent[joint]]), world[joint]))]
    write_clip(writer, duelist, f'hand_closed_{side.lower()}', [0.0], rotations)

def write_clip(writer, gltf, clip, times, rotations, hips=None):
    nodes = {gltf['nodes'][i]['name'].removeprefix(PREFIX): i for i in gltf['skins'][0]['joints']}
    animation = {'name': clip, 'channels': [], 'samplers': []}
    keys = writer.add([[t] for t in times], 5126, 'SCALAR', bounds=True)
    def track(node, path, rows, kind):
        animation['samplers'].append({'input': keys, 'output': writer.add(rows, 5126, kind), 'interpolation': 'LINEAR'})
        animation['channels'].append({'sampler': len(animation['samplers']) - 1, 'target': {'node': node, 'path': path}})
    if hips:
        track(nodes['Hips'], 'translation', hips, 'VEC3')
    for name, rows in rotations.items():
        track(nodes[name], 'rotation', rows, 'VEC4')
    writer.gltf['animations'].append(animation)

# ---------------------------------------------------------------- the picture

def read_png(data):
    at, packed = 8, b''
    while at < len(data):
        size, kind = struct.unpack_from('>I4s', data, at)
        chunk = data[at + 8:at + 8 + size]
        if kind == b'IHDR':
            width, height, depth, color, _, _, interlace = struct.unpack('>IIBBBBB', chunk)
            assert depth == 8 and color in (2, 6) and not interlace, 'expected an 8 bit RGB or RGBA png'
        elif kind == b'IDAT':
            packed += chunk
        at += 12 + size
    raw, channels = zlib.decompress(packed), 3 if color == 2 else 4
    stride, last, rows = width * channels, bytearray(width * channels), []
    for y in range(height):
        start = y * (stride + 1)
        method, line = raw[start], bytearray(raw[start + 1:start + 1 + stride])
        if method == 1:
            for i in range(channels, stride): line[i] = (line[i] + line[i - channels]) & 255
        elif method == 2:
            for i in range(stride): line[i] = (line[i] + last[i]) & 255
        elif method == 3:
            for i in range(stride): line[i] = (line[i] + ((line[i - channels] if i >= channels else 0) + last[i]) // 2) & 255
        elif method == 4:
            for i in range(stride):
                a, b, c = (line[i - channels], last[i], last[i - channels]) if i >= channels else (0, last[i], 0)
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[i] = (line[i] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append(line)
        last = line
    pixels = bytearray(b'\xff' * (width * height * 4))
    flat = b''.join(rows)
    for c in range(3):
        pixels[c::4] = flat[c::channels]
    return width, height, pixels

def write_png(path, width, height, pixels):
    def chunk(kind, data): return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    # Each row as its difference from the one above, which packs far better than the bytes themselves.
    raw, last = bytearray(), bytes(width * 4)
    for y in range(height):
        line = pixels[y * width * 4:(y + 1) * width * 4]
        raw += b'\x02' + bytes((a - b) & 255 for a, b in zip(line, last))
        last = line
    Path(path).write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 6, 0, 0, 0))
                           + chunk(b'IDAT', zlib.compress(bytes(raw), 9)) + chunk(b'IEND', b''))

def mark_visor(width, height, pixels, positions, uvs, indices):
    """Alpha 0 on the dark of the helmet's eye slit, found by where on the model each texel lies."""
    marked = 0
    for t in range(0, len(indices), 3):
        corners = [positions[i] for i in indices[t:t + 3]]
        if not all(1.66 < p[1] < 1.78 and p[2] > 0.03 for p in corners):
            continue
        (ax, ay), (bx, by), (cx, cy) = [(uvs[i][0] * width - 0.5, uvs[i][1] * height - 0.5) for i in indices[t:t + 3]]
        area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax)
        if abs(area) < 1e-6:
            continue
        for y in range(math.floor(min(ay, by, cy)), math.ceil(max(ay, by, cy)) + 1):
            for x in range(math.floor(min(ax, bx, cx)), math.ceil(max(ax, bx, cx)) + 1):
                v = ((x - ax) * (cy - ay) - (y - ay) * (cx - ax)) / area
                w = ((bx - ax) * (y - ay) - (by - ay) * (x - ax)) / area
                if min(v, w, 1 - v - w) < -0.03:
                    continue
                height_on_model = (1 - v - w) * corners[0][1] + v * corners[1][1] + w * corners[2][1]
                at = (y % height * width + x % width) * 4
                if VISOR[0] < height_on_model < VISOR[1] and sum(pixels[at:at + 3]) < 3 * 62:
                    marked += pixels[at + 3] == 255
                    pixels[at + 3] = 0
    print('visor texels:', marked)

VISOR = (1.698, 1.738)

# ----------------------------------------------------------------

# Magic is the free hand's, and the clips cast with the right: mirrored, the sword hand is the idle one.
CLIPS = {
    'slash': {},
    'backhand': {},
    'overhead': {},
    'roll': {'in_place': True},
    'hit_reaction': {'in_place': True},
    'cast_right': {'of': 'cast', 'in_place': True},
    'cast_left': {'of': 'cast', 'in_place': True, 'mirrored': True},
    'ground_slam': {'mirrored': True},
}

def main(source, models, study1):
    source, models, study1 = Path(source), Path(models), Path(study1)
    gltf, blob = load(source / 'duelist_rigged.glb')
    primitive = gltf['meshes'][0]['primitives'][0]
    columns = {name: (read(gltf, blob, index), gltf['accessors'][index]) for name, index in primitive['attributes'].items()}
    indices = [i[0] for i in read(gltf, blob, primitive['indices'])]
    bind = read(gltf, blob, gltf['skins'][0]['inverseBindMatrices'])

    view = gltf['bufferViews'][gltf['images'][0]['bufferView']]
    width, height, pixels = read_png(blob[view['byteOffset']:view['byteOffset'] + view['byteLength']])
    mark_visor(width, height, pixels, columns['POSITION'][0], columns['TEXCOORD_0'][0], indices)
    write_png(models / 'duelist_skin.png', width, height, pixels)

    def skeleton():
        kept = {key: json.loads(json.dumps(gltf[key])) for key in ('asset', 'scene', 'scenes', 'nodes', 'skins') if key in gltf}
        writer = Writer(kept)
        kept['skins'][0]['inverseBindMatrices'] = writer.add(bind, 5126, 'MAT4')
        return writer

    writer = skeleton()
    attributes = {name: writer.add(rows, a['componentType'], a['type'], name == 'POSITION', 34962) for name, (rows, a) in columns.items()}
    writer.gltf['meshes'] = [{'name': 'duelist', 'primitives': [{'attributes': attributes, 'indices': writer.add([[i] for i in indices], 5123, 'SCALAR', target=34963)}]}]
    writer.save(models / 'duelist.glb')

    writer = skeleton()
    for node in writer.gltf['nodes']:
        node.pop('mesh', None), node.pop('skin', None)
    writer.gltf['animations'] = []
    man, man_blob = load(study1 / 'man.glb')
    clips, clips_blob = load(study1 / 'man_anims.glb')
    # The man's bind pose is with his mesh, and his clips in a file of their own: one glb to read both from.
    base = len(man_blob)
    views = len(man['bufferViews'])
    accessors = len(man['accessors'])
    man['bufferViews'] += [v | {'byteOffset': v.get('byteOffset', 0) + base} for v in clips['bufferViews']]
    man['accessors'] += [a | {'bufferView': a['bufferView'] + views} for a in clips['accessors']]
    names = {n.get('name'): i for i, n in enumerate(man['nodes'])}
    man['animations'] = [{'name': a['name'], 'samplers': [s | {'input': s['input'] + accessors, 'output': s['output'] + accessors} for s in a['samplers']],
                          'channels': [c | {'target': c['target'] | {'node': names[clips['nodes'][c['target']['node']]['name']]}} for c in a['channels']]}
                         for a in clips['animations']]
    # In the clips' own file the root bone already stands upright.
    man['nodes'][names[PREFIX + 'Hips']]['rotation'] = [0, 0, 0, 1]
    for clip in ('idle', 'run_forward'):
        retarget(man, man_blob + clips_blob, gltf, blob, writer, clip)
    for clip, options in CLIPS.items():
        copy_clip(source / 'clips' / f"{options.get('of', clip)}.glb", gltf, blob, writer, clip, options.get('in_place', False), options.get('mirrored', False))
    for side in ('Left', 'Right'):
        fist(gltf, blob, writer, side)
    writer.save(models / 'duelist_anims.glb')

if __name__ == '__main__':
    strip(*sys.argv[2:]) if sys.argv[1] == 'strip' else main(*sys.argv[1:])
