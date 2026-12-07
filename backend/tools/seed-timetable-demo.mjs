// Tạo dữ liệu giả cho thời khóa biểu (chỉ dùng trên máy dev, D-57).
// Chạy khi backend đang chạy ở http://localhost:5136:
//   node backend/tools/seed-timetable-demo.mjs            -> tạo dữ liệu tuần hiện tại
//   node backend/tools/seed-timetable-demo.mjs clean      -> xóa các lớp demo đã xếp (tuần hiện tại và tuần sau)
// Tài khoản demo (Giáo viên demo.gv1..6, Trợ giảng demo.tg1..6) dùng mật khẩu DEMO_PASSWORD bên dưới.
// Lớp demo có mã bắt đầu bằng "DEMO-". Không xóa cứng tài khoản / lớp (D-16): khóa / ngừng tay nếu cần.

const API = process.env.API ?? "http://localhost:5136/api";
const ADMIN_USER = process.env.ADMIN_USER ?? "admin";
const ADMIN_PASSWORD = process.env.ADMIN_PASSWORD ?? "Admin@123456";
const DEMO_PASSWORD = "DemoGv@2026";

const TEACHERS = ["Nguyễn Văn An", "Trần Thị Bình", "Lê Hoàng Cường", "Phạm Thu Dung", "Hoàng Minh Đức", "Vũ Thị Hà"];
const ASSISTANTS = ["Đỗ Quang Huy", "Bùi Thị Lan", "Ngô Văn Long", "Đặng Thị Mai", "Lý Minh Nam", "Trịnh Thu Phương"];
const CLASSES = { THCS: ["6A1", "6A2", "7A1", "7A2", "8A1", "9A1"], THPT: ["10A1", "10A2", "11A1", "11A2", "12A1"] };
const SUBJECTS = ["Toán", "Ngữ văn", "Tiếng Anh", "Vật lý", "Hóa học"];
const EXTRA_SHIFTS = [
  { code: "DEMO_TOI_1", label: "Tối 1", time: "17:30 – 19:30" },
  { code: "DEMO_TOI_2", label: "Tối 2", time: "19:30 – 21:30" },
];
const THPT_ROOMS = ["phòng 301", "phòng 302", "phòng 303"];

let token = "";
async function call(method, path, body) {
  const res = await fetch(API + path, {
    method,
    headers: { "Content-Type": "application/json", ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const json = res.status === 204 ? null : await res.json().catch(() => null);
  return { ok: res.ok, status: res.status, data: json?.data, errors: json?.errors };
}

function mondayOf(d) {
  const x = new Date(d);
  x.setDate(x.getDate() - ((x.getDay() + 6) % 7));
  return `${x.getFullYear()}-${String(x.getMonth() + 1).padStart(2, "0")}-${String(x.getDate()).padStart(2, "0")}`;
}

async function main() {
  const login = await call("POST", "/auth/login", { userName: ADMIN_USER, password: ADMIN_PASSWORD });
  if (!login.ok) throw new Error("Đăng nhập admin thất bại: " + JSON.stringify(login.errors));
  token = login.data.accessToken;
  const week = mondayOf(new Date());
  const next = mondayOf(new Date(Date.now() + 7 * 864e5));

  const classes = (await call("GET", "/classes?page=1&pageSize=100")).data.items;
  const demoClassNames = new Set(classes.filter((c) => c.code.startsWith("DEMO-")).map((c) => c.name));

  if (process.argv[2] === "clean") {
    let n = 0;
    for (const w of [week, next]) {
      const tt = (await call("GET", `/timetable?week=${w}`)).data;
      for (const s of tt.slots.filter((x) => demoClassNames.has(x.className))) {
        if ((await call("DELETE", `/timetable/slots/${s.id}`)).ok) n++;
      }
    }
    console.log(`Đã xóa ${n} lớp demo khỏi thời khóa biểu.`);
    return;
  }

  // 1. Tài khoản Giáo viên / Trợ giảng
  const roles = (await call("GET", "/roles")).data;
  const roleId = (code) => roles.find((r) => r.code === code).id;
  let staff = (await call("GET", "/timetable/staff")).data;
  const ensureUser = async (prefix, i, fullName, role) => {
    const userName = `demo.${prefix}${i + 1}`;
    if (staff.some((s) => s.userName === userName)) return;
    const r = await call("POST", "/users", {
      userName, email: `${userName}@demo.local`, fullName, password: DEMO_PASSWORD, roleIds: [roleId(role)], groupIds: [],
    });
    if (!r.ok) console.warn("Không tạo được", userName, JSON.stringify(r.errors));
  };
  for (const [i, n] of TEACHERS.entries()) await ensureUser("gv", i, n, "TEACHER");
  for (const [i, n] of ASSISTANTS.entries()) await ensureUser("tg", i, n, "TEACHING_ASSISTANT");
  staff = (await call("GET", "/timetable/staff")).data;
  const teachers = staff.filter((s) => s.userName.startsWith("demo.gv"));
  const assistants = staff.filter((s) => s.userName.startsWith("demo.tg"));

  // 2. Lớp học demo
  for (const name of [...CLASSES.THCS, ...CLASSES.THPT]) {
    if (classes.some((c) => c.code === `DEMO-${name}`)) continue;
    const r = await call("POST", "/classes", { code: `DEMO-${name}`, name, schoolYear: "2026-2027", description: "Lớp demo thời khóa biểu" });
    if (!r.ok) console.warn("Không tạo được lớp", name, JSON.stringify(r.errors));
  }

  // 3. Khung giờ, ngày, phòng (giữ cấu hình sẵn có, chỉ thêm)
  let tt = (await call("GET", `/timetable?week=${week}`)).data;
  const shifts = [...tt.shifts];
  for (const sh of EXTRA_SHIFTS) if (!shifts.some((x) => x.code === sh.code)) shifts.push(sh);
  await call("PUT", `/timetable/shifts?fromWeek=${week}`, { shifts });
  const layout = tt.layout;
  await call("PUT", `/timetable/layout?fromWeek=${week}`, {
    days: [...new Set([...layout.days, 1, 2, 3, 4, 5, 6, 7])],
    thcsRooms: layout.thcsRooms.length ? layout.thcsRooms : ["phòng 201", "phòng 202", "phòng 203"],
    thptRooms: [...new Set([...layout.thptRooms, ...THPT_ROOMS])],
  });
  tt = (await call("GET", `/timetable?week=${week}`)).data;

  // 4. Xếp lớp tuần hiện tại: Thứ 2 → Thứ 7, mỗi ô lấp ~60%, tránh trùng người (backend chặn thêm lần nữa)
  let created = 0;
  let seq = 0;
  for (const level of ["THCS", "THPT"]) {
    const rooms = level === "THCS" ? tt.layout.thcsRooms : tt.layout.thptRooms;
    for (let day = 1; day <= 6; day++) {
      for (const [si, sh] of tt.shifts.entries()) {
        for (const [ri, room] of rooms.entries()) {
          seq++;
          if ((day * 7 + si * 3 + ri * 5 + (level === "THPT" ? 2 : 0)) % 5 >= 3) continue; // để trống ~40%
          const busy = new Set(
            tt.slots.filter((s) => s.dayOfWeek === day && s.shiftCode === sh.code).flatMap((s) => [s.teacherId, s.assistant1Id, s.assistant2Id]),
          );
          if (tt.slots.some((s) => s.dayOfWeek === day && s.shiftCode === sh.code && (s.room ?? "").toUpperCase() === room.toUpperCase())) continue;
          const teacher = teachers.map((_, i) => teachers[(seq + i) % teachers.length]).find((t) => !busy.has(t.id));
          const tas = assistants.map((_, i) => assistants[(seq + i) % assistants.length]).filter((a) => !busy.has(a.id));
          const names = CLASSES[level];
          const body = {
            weekStart: week,
            dayOfWeek: day,
            shiftCode: sh.code,
            level,
            isTc: seq % 9 === 0,
            subject: SUBJECTS[seq % SUBJECTS.length],
            className: names[seq % names.length],
            room,
            teacherId: teacher?.id ?? null,
            assistant1Id: tas[0]?.id ?? null,
            assistant2Id: seq % 3 === 0 ? (tas[1]?.id ?? null) : null,
          };
          const r = await call("POST", "/timetable/slots", body);
          if (r.ok) {
            created++;
            tt.slots.push(r.data);
          } else console.warn("Bỏ qua", level, day, sh.label, room, r.errors?.[0]?.code);
        }
      }
    }
  }
  console.log(`Xong: ${teachers.length} giáo viên, ${assistants.length} trợ giảng demo; đã xếp ${created} lớp cho tuần ${week}.`);
}

main().catch((e) => {
  console.error(e);
  process.exit(1);
});
