using System.Data;
using Microsoft.Data.SqlClient;

namespace QLThiTN.WinForms.Services;

public sealed class PersonRecord
{
    public Dictionary<string, string> HoSo { get; set; } = [];
    public int TaiKhoanID { get; set; }
    public string VaiTro { get; set; } = "HocVien";
    public string TenDangNhap { get; set; } = "";
    public string Email { get; set; } = "";
    public string HoTen { get; set; } = "";
    public string? SoDienThoai { get; set; }
    public DateTime? NgaySinh { get; set; }
    public string LoaiHocVien { get; set; } = "HocSinh";
    public string LoaiGoi { get; set; } = "MienPhi";
    public string NguonTaiKhoan { get; set; } = "TrungTam";
    public string TrangThai { get; set; } = "HoatDong";
    public List<int> MonHocIds { get; set; } = [];
}

/// <summary>Quản lý hồ sơ học viên/giáo viên cùng tài khoản đăng nhập trong một giao dịch.</summary>
public sealed class PersonManagementService
{
    /// <summary>Danh sách thuần thông tin cá nhân, không chứa tài khoản, quyền hoặc VIP.</summary>
    public DataTable LayThongTinCaNhan(string vaiTro, string? tuKhoa)
    {
        Session.YeuCauQuanTriVien();
        if (vaiTro is not ("HocVien" or "GiaoVien"))
            throw new ArgumentException("Vai trò không hợp lệ.", nameof(vaiTro));

        var table = vaiTro;
        var idColumn = vaiTro == "HocVien" ? "HocVienID" : "GiaoVienID";
        var personalFields = ProfileFields.ForRole(vaiTro);
        var extra = string.Join(",", personalFields.Select(field => $"p.[{field.Key}]"));
        var studentType = vaiTro == "HocVien"
            ? ", CASE p.LoaiHocVien WHEN N'HocSinh' THEN N'Học sinh' WHEN N'SinhVien' THEN N'Sinh viên' ELSE N'Tự do' END AS LoaiHocVienHienThi"
            : "";
        return Database.Query($@"
            SELECT p.[{idColumn}],p.HoTen,p.SoDienThoai,p.NgaySinh{studentType},{extra}
            FROM [{table}] p
            WHERE (@q=N'' OR p.HoTen LIKE N'%'+@q+N'%' OR p.SoDienThoai LIKE N'%'+@q+N'%'
                OR p.DiaChi LIKE N'%'+@q+N'%' OR p.NguoiLienHe LIKE N'%'+@q+N'%')
            ORDER BY p.HoTen", p => p.AddWithValue("@q", tuKhoa?.Trim() ?? ""));
    }

    public DataTable LayDanhSach(string vaiTro, string? tuKhoa, string? trangThai)
    {
        Session.YeuCauQuanTriVien();
        if (vaiTro == "HocVien")
            return Database.Query(@"
                SELECT tk.TaiKhoanID, CONCAT('TK', FORMAT(tk.TaiKhoanID, '000000')) AS MaTaiKhoan,
                       hv.HocVienID, hv.HoTen, tk.TenDangNhap, tk.Email,
                       hv.SoDienThoai, hv.NgaySinh, hv.LoaiHocVien, hv.LoaiGoi, hv.NguonTaiKhoan, tk.TrangThai,
                       CASE hv.LoaiHocVien WHEN N'HocSinh' THEN N'Học sinh' WHEN N'SinhVien' THEN N'Sinh viên'
                           ELSE N'Tự do' END AS LoaiHocVienHienThi,
                       CASE
                           WHEN hv.LoaiGoi=N'DongPhi' AND (hv.VipExpiresUtc IS NULL OR hv.VipExpiresUtc > SYSUTCDATETIME()) AND hv.NguonTaiKhoan=N'TrungTam' THEN N'VIP cá nhân & trung tâm'
                           WHEN hv.LoaiGoi=N'DongPhi' AND (hv.VipExpiresUtc IS NULL OR hv.VipExpiresUtc > SYSUTCDATETIME()) THEN N'VIP cá nhân'
                           WHEN hv.NguonTaiKhoan=N'TrungTam' THEN N'VIP trung tâm'
                           ELSE N'Miễn phí'
                       END AS LoaiGoiHienThi,
                       CASE hv.NguonTaiKhoan WHEN N'TrungTam' THEN N'Học viên trung tâm' ELSE N'Vãng lai' END AS QuanHeTrungTam,
                       STUFF((SELECT N', ' + lh.TenLop + N' — ' + mh.TenMon
                           FROM HocVien_Lop hl
                           JOIN LopHoc lh ON lh.LopHocID=hl.LopHocID
                           JOIN KhoaHoc kh ON kh.KhoaHocID=lh.KhoaHocID
                           JOIN MonHoc mh ON mh.MonHocID=kh.MonHocID
                           WHERE hl.HocVienID=hv.HocVienID AND hl.TrangThai=N'DangHoc'
                           ORDER BY lh.TenLop
                           FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, N'') AS LopDangHoc,
                       CASE tk.TrangThai WHEN N'Khoa' THEN N'Đã khóa' ELSE N'Hoạt động' END AS TrangThaiHienThi,
                       (SELECT COUNT(*) FROM HocVien_Lop hl WHERE hl.HocVienID=hv.HocVienID
                           AND hl.TrangThai=N'DangHoc') AS SoLop, tk.NgayTao
                FROM HocVien hv JOIN TaiKhoan tk ON tk.TaiKhoanID=hv.TaiKhoanID
                WHERE tk.VaiTro=N'HocVien'
                  AND (@id = 0 OR tk.TaiKhoanID = @id)
                  AND (@status=N'' OR tk.TrangThai=@status)
                  AND (@q=N'' OR hv.HoTen LIKE N'%'+@q+N'%' OR tk.TenDangNhap LIKE N'%'+@q+N'%'
                      OR tk.Email LIKE N'%'+@q+N'%' OR hv.SoDienThoai LIKE N'%'+@q+N'%'
                      OR EXISTS (SELECT 1 FROM HocVien_Lop hl JOIN LopHoc lh ON lh.LopHocID=hl.LopHocID
                          WHERE hl.HocVienID=hv.HocVienID AND lh.TenLop LIKE N'%'+@q+N'%'))
                ORDER BY hv.HocVienID DESC", p => BindFilter(p, tuKhoa, trangThai));
        if (vaiTro == "GiaoVien")
            return Database.Query(@"
                SELECT tk.TaiKhoanID, CONCAT('TK', FORMAT(tk.TaiKhoanID, '000000')) AS MaTaiKhoan,
                       gv.GiaoVienID, gv.HoTen, tk.TenDangNhap, tk.Email,
                       gv.SoDienThoai, tk.TrangThai,
                       CASE tk.TrangThai WHEN N'Khoa' THEN N'Đã khóa' ELSE N'Hoạt động' END AS TrangThaiHienThi,
                       STUFF((SELECT N', ' + mh.TenMon FROM GiaoVien_MonHoc gm
                           JOIN MonHoc mh ON mh.MonHocID=gm.MonHocID
                           WHERE gm.GiaoVienID=gv.GiaoVienID ORDER BY mh.TenMon
                           FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, N'') AS MonPhuTrach,
                       (SELECT COUNT(*) FROM PhanCongGiangDay pc WHERE pc.GiaoVienID=gv.GiaoVienID) AS SoLop,
                       (SELECT COUNT(*) FROM CauHoi c WHERE c.NguoiTaoID=gv.TaiKhoanID) AS SoCauHoi,
                       tk.NgayTao
                FROM GiaoVien gv JOIN TaiKhoan tk ON tk.TaiKhoanID=gv.TaiKhoanID
                WHERE tk.VaiTro=N'GiaoVien'
                  AND (@id = 0 OR tk.TaiKhoanID = @id)
                  AND (@status=N'' OR tk.TrangThai=@status)
                  AND (@q=N'' OR gv.HoTen LIKE N'%'+@q+N'%' OR tk.TenDangNhap LIKE N'%'+@q+N'%'
                      OR tk.Email LIKE N'%'+@q+N'%' OR gv.SoDienThoai LIKE N'%'+@q+N'%'
                      OR EXISTS (SELECT 1 FROM GiaoVien_MonHoc gm JOIN MonHoc mh ON mh.MonHocID=gm.MonHocID
                          WHERE gm.GiaoVienID=gv.GiaoVienID AND mh.TenMon LIKE N'%'+@q+N'%'))
                ORDER BY gv.GiaoVienID DESC", p => BindFilter(p, tuKhoa, trangThai));
        throw new ArgumentException("Vai trò không hợp lệ.", nameof(vaiTro));
    }

    private static void BindFilter(SqlParameterCollection p, string? tuKhoa, string? trangThai)
    {
        var id = DirectoryRules.SearchId(tuKhoa, "TK");
        p.AddWithValue("@id", id);
        p.AddWithValue("@q", id > 0 ? "" : tuKhoa?.Trim() ?? "");
        p.AddWithValue("@status", trangThai ?? "");
    }

    public DataTable LayDanhSachMonHoc()
    {
        Session.YeuCauQuanTriVien();
        return Database.Query("SELECT MonHocID, TenMon FROM MonHoc ORDER BY TenMon");
    }

    public PersonRecord? LayChiTiet(string vaiTro, int taiKhoanId)
    {
        Session.YeuCauQuanTriVien();
        if (vaiTro is not ("HocVien" or "GiaoVien")) throw new ArgumentException("Vai trò không hợp lệ.");
        var profile = vaiTro == "HocVien" ? "HocVien" : "GiaoVien";
        var extras = vaiTro == "HocVien"
            ? "p.NgaySinh, p.LoaiHocVien, p.LoaiGoi, p.NguonTaiKhoan"
            : "p.NgaySinh, CAST(NULL AS nvarchar(50)) AS LoaiHocVien, CAST(NULL AS nvarchar(20)) AS LoaiGoi, CAST(NULL AS nvarchar(20)) AS NguonTaiKhoan";
        var profileFields = ProfileFields.ForRole(vaiTro);
        var data = Database.Query($@"
            SELECT tk.TaiKhoanID, tk.VaiTro, tk.TenDangNhap, tk.Email, tk.TrangThai,
                   p.HoTen, p.SoDienThoai, {extras}, {string.Join(",", profileFields.Select(f => "p." + f.Key))}
            FROM TaiKhoan tk JOIN {profile} p ON p.TaiKhoanID=tk.TaiKhoanID
            WHERE tk.TaiKhoanID=@id AND tk.VaiTro=@role", p =>
        {
            p.AddWithValue("@id", taiKhoanId);
            p.AddWithValue("@role", vaiTro);
        });
        if (data.Rows.Count == 0) return null;
        var r = data.Rows[0];
        var item = new PersonRecord
        {
            TaiKhoanID = taiKhoanId,
            VaiTro = vaiTro,
            TenDangNhap = r["TenDangNhap"].ToString() ?? "",
            Email = r["Email"].ToString() ?? "",
            HoTen = r["HoTen"].ToString() ?? "",
            SoDienThoai = r["SoDienThoai"] == DBNull.Value ? null : r["SoDienThoai"].ToString(),
            NgaySinh = r["NgaySinh"] == DBNull.Value ? null : Convert.ToDateTime(r["NgaySinh"]),
            LoaiHocVien = r["LoaiHocVien"] == DBNull.Value ? "HocSinh" : r["LoaiHocVien"].ToString()!,
            LoaiGoi = r["LoaiGoi"] == DBNull.Value ? "MienPhi" : r["LoaiGoi"].ToString()!,
            NguonTaiKhoan = r["NguonTaiKhoan"] == DBNull.Value ? "TrungTam" : r["NguonTaiKhoan"].ToString()!,
            TrangThai = r["TrangThai"].ToString() ?? "HoatDong"
        };
        foreach (var field in profileFields) item.HoSo[field.Key] = r[field.Key].ToString() ?? "";
        if (vaiTro == "GiaoVien")
            item.MonHocIds = Database.ReadList(@"
                SELECT gm.MonHocID FROM GiaoVien_MonHoc gm
                JOIN GiaoVien gv ON gv.GiaoVienID=gm.GiaoVienID
                WHERE gv.TaiKhoanID=@id", reader => reader.GetInt32(0),
                p => p.AddWithValue("@id", taiKhoanId));
        return item;
    }

    public (bool Ok, string Message, int TaiKhoanID) Luu(PersonRecord item, string? matKhau)
    {
        Session.YeuCauQuanTriVien();
        if (item.VaiTro is not ("HocVien" or "GiaoVien")) return (false, "Vai trò không hợp lệ.", 0);
        item.TenDangNhap = item.TenDangNhap.Trim();
        item.Email = item.Email.Trim();
        item.HoTen = item.HoTen.Trim();
        item.SoDienThoai = string.IsNullOrWhiteSpace(item.SoDienThoai) ? null : item.SoDienThoai.Trim();
        var profileFields = ProfileFields.ForRole(item.VaiTro);
        foreach (var field in profileFields)
        {
            var value = item.HoSo.GetValueOrDefault(field.Key, "").Trim();
            if (value.Length > 500) return (false, field.Caption + " tối đa 500 ký tự.", 0);
            var validatePhone = field.Key switch
            {
                "SdtCha" => item.HoSo.GetValueOrDefault("TinhTrangCha", "").Trim() == "Còn sống",
                "SdtMe" => item.HoSo.GetValueOrDefault("TinhTrangMe", "").Trim() == "Còn sống",
                _ => true
            };
            if (field.Key.StartsWith("Sdt") && validatePhone && value.Length > 0 &&
                (value.Count(char.IsDigit) is < 9 or > 15 || value.Any(c => !char.IsDigit(c) && c is not ('+' or '-' or ' ' or '(' or ')'))))
                return (false, field.Caption + " không hợp lệ (9–15 chữ số).", 0);
            item.HoSo[field.Key] = value;
        }
        if (item.VaiTro == "HocVien")
        foreach (var parent in new[] { (Status: "TinhTrangCha", Name: "HoTenCha", Phone: "SdtCha", Label: "cha"),
                                        (Status: "TinhTrangMe", Name: "HoTenMe", Phone: "SdtMe", Label: "mẹ") })
        {
            var status = item.HoSo.GetValueOrDefault(parent.Status, "");
            // Bỏ trống toàn bộ cụm cha/mẹ đồng nghĩa chưa cung cấp thông tin.
            // Chuẩn hóa về trạng thái cũ đã có trong DB để không cần thay đổi schema.
            if (string.IsNullOrWhiteSpace(status))
            {
                item.HoSo[parent.Status] = "Không rõ thông tin";
                item.HoSo[parent.Name] = "";
                item.HoSo[parent.Phone] = "";
                continue;
            }
            if (status is not ("Còn sống" or "Đã mất" or "Không rõ thông tin"))
                return (false, $"Hãy chọn tình trạng của {parent.Label}.", 0);
            if (status == "Còn sống")
            {
                if (string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault(parent.Name)))
                    return (false, $"Họ tên {parent.Label} là thông tin bắt buộc khi chọn Còn sống.", 0);
                if (string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault(parent.Phone)))
                    return (false, $"Số điện thoại {parent.Label} là thông tin bắt buộc khi chọn Còn sống.", 0);
            }
            else
            {
                item.HoSo[parent.Phone] = "";
                if (status == "Không rõ thông tin") item.HoSo[parent.Name] = "";
            }
        }
        if (item.NgaySinh is { } date && (date.Date > DateTime.Today || date.Year < 1900))
            return (false, "Ngày sinh không hợp lệ.", 0);
        var bothParentsDeceased = item.VaiTro == "HocVien" &&
                                  item.HoSo.GetValueOrDefault("TinhTrangCha") == "Đã mất" &&
                                  item.HoSo.GetValueOrDefault("TinhTrangMe") == "Đã mất";
        var guardianRequired = bothParentsDeceased && item.NgaySinh is { } guardianBirth &&
                               guardianBirth.Date > DateTime.Today.AddYears(-18);
        if (item.VaiTro == "HocVien" && !guardianRequired)
            foreach (var key in new[] { "HoTenNguoiGiamHo", "QuanHeNguoiGiamHo", "SdtNguoiGiamHo" })
                item.HoSo[key] = "";
        if (item.TaiKhoanID == 0 && (item.TenDangNhap.Length is < 3 or > 50 || item.TenDangNhap.Any(char.IsWhiteSpace)))
            return (false, "Tên đăng nhập phải có 3–50 ký tự và không chứa khoảng trắng.", 0);
        if (item.HoTen.Length is < 2 or > 100) return (false, "Họ tên phải có 2–100 ký tự.", 0);
        if (!DirectoryRules.ValidEmail(item.Email))
            return (false, "Email không hợp lệ. Hãy kiểm tra lại địa chỉ và phần tên miền sau dấu @ (tối đa 100 ký tự).", 0);
        if (item.SoDienThoai != null && (item.SoDienThoai.Length is < 9 or > 20 ||
            item.SoDienThoai.Any(c => !char.IsDigit(c) && c is not ('+' or '-' or ' '))))
            return (false, "Số điện thoại phải có 9–20 ký tự gồm số, dấu +, dấu - hoặc khoảng trắng.", 0);
        if (item.TaiKhoanID == 0)
        {
            if (item.SoDienThoai == null) return (false, "Số điện thoại là thông tin bắt buộc.", 0);
            if (!item.NgaySinh.HasValue) return (false, "Ngày sinh là thông tin bắt buộc.", 0);
            var missing = ProfileFields.RequiredForRole(item.VaiTro)
                .FirstOrDefault(field => string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault(field.Key)));
            if (!string.IsNullOrEmpty(missing.Key))
                return (false, missing.Caption + " là thông tin bắt buộc.", 0);
        }
        if (item.VaiTro == "HocVien" && item.NgaySinh is { } studentBirth &&
            studentBirth.Date > DateTime.Today.AddYears(-18))
        {
            var hasFather = item.HoSo.GetValueOrDefault("TinhTrangCha") == "Còn sống" &&
                            !string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault("HoTenCha")) &&
                            !string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault("SdtCha"));
            var hasMother = item.HoSo.GetValueOrDefault("TinhTrangMe") == "Còn sống" &&
                            !string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault("HoTenMe")) &&
                            !string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault("SdtMe"));
            var hasGuardian = guardianRequired &&
                              !string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault("HoTenNguoiGiamHo")) &&
                              !string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault("QuanHeNguoiGiamHo")) &&
                              !string.IsNullOrWhiteSpace(item.HoSo.GetValueOrDefault("SdtNguoiGiamHo"));
            if (!hasFather && !hasMother && !hasGuardian)
                return (false, bothParentsDeceased
                    ? "Học viên dưới 18 tuổi có cả cha và mẹ đã mất phải nhập đầy đủ họ tên, quan hệ và số điện thoại người giám hộ."
                    : "Học viên dưới 18 tuổi phải nhập đầy đủ họ tên và số điện thoại của ít nhất một cha hoặc mẹ.", 0);
        }
        if (item.TrangThai is not ("HoatDong" or "Khoa")) return (false, "Trạng thái không hợp lệ.", 0);
        if (item.TaiKhoanID == 0 && (matKhau?.Length ?? 0) < 6)
            return (false, "Mật khẩu mới phải có ít nhất 6 ký tự.", 0);
        if (!string.IsNullOrEmpty(matKhau) && matKhau.Length < 6)
            return (false, "Mật khẩu phải có ít nhất 6 ký tự.", 0);
        if (item.VaiTro == "HocVien")
        {
            if (item.LoaiHocVien is not ("HocSinh" or "TuDo")) return (false, "Chọn loại học viên: Học sinh hoặc Tự do.", 0);
            if (item.LoaiGoi is not ("MienPhi" or "DongPhi")) return (false, "Gói học viên không hợp lệ.", 0);
            if (item.TaiKhoanID == 0)
            {
                item.NguonTaiKhoan = item.LoaiHocVien == "TuDo" ? "VangLai" : "TrungTam";
                if (item.LoaiHocVien == "TuDo") item.LoaiGoi = "MienPhi";
            }
            if (item.NgaySinh is { } birth && (birth.Date > DateTime.Today || birth.Year < 1900))
                return (false, "Ngày sinh phải nằm trong khoảng từ năm 1900 đến hôm nay.", 0);
        }
        else
        {
            item.MonHocIds = item.MonHocIds.Distinct().ToList();
            if (item.MonHocIds.Count == 0) return (false, "Hãy chọn ít nhất một môn để giáo viên thấy ngân hàng câu hỏi.", 0);
            var allSubjects = LayDanhSachMonHoc().Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["MonHocID"])).ToHashSet();
            if (item.MonHocIds.Any(id => !allSubjects.Contains(id))) return (false, "Có môn học không còn tồn tại.", 0);
        }

        using var conn = Database.Open();
        using var tx = conn.BeginTransaction();
        var oldPackage = "MienPhi";
        try
        {
            int id = item.TaiKhoanID;
            if (id == 0)
            {
                using var cmd = new SqlCommand(@"
                    INSERT INTO TaiKhoan(TenDangNhap,MatKhau,Email,VaiTro,TrangThai,NgayTao)
                    VALUES(@user,@password,@email,@role,@status,SYSDATETIME());
                    SELECT CAST(SCOPE_IDENTITY() AS int);", conn, tx);
                cmd.Parameters.AddWithValue("@user", item.TenDangNhap);
                cmd.Parameters.AddWithValue("@password", PasswordHelper.Hash(matKhau!));
                cmd.Parameters.AddWithValue("@email", item.Email);
                cmd.Parameters.AddWithValue("@role", item.VaiTro);
                cmd.Parameters.AddWithValue("@status", item.TrangThai);
                id = Convert.ToInt32(cmd.ExecuteScalar());
                if (item.VaiTro == "HocVien")
                {
                    using var profile = new SqlCommand(@"
                        INSERT INTO HocVien(TaiKhoanID,HoTen,SoDienThoai,NgaySinh,LoaiHocVien,LoaiGoi,NguonTaiKhoan)
                        VALUES(@id,@name,@phone,@birth,@type,@package,@source)", conn, tx);
                    BindStudent(profile, id, item);
                    profile.Parameters.AddWithValue("@source", item.NguonTaiKhoan);
                    profile.ExecuteNonQuery();
                }
                else
                {
                    using var profile = new SqlCommand(@"
                        INSERT INTO GiaoVien(TaiKhoanID,HoTen,SoDienThoai) VALUES(@id,@name,@phone)", conn, tx);
                    BindTeacher(profile, id, item);
                    profile.ExecuteNonQuery();
                }
            }
            else
            {
                using var find = new SqlCommand(@"
                    SELECT tk.VaiTro, tk.TenDangNhap, hv.LoaiGoi, hv.NguonTaiKhoan FROM TaiKhoan tk
                    LEFT JOIN HocVien hv ON hv.TaiKhoanID=tk.TaiKhoanID WHERE tk.TaiKhoanID=@id", conn, tx);
                find.Parameters.AddWithValue("@id", id);
                using var reader = find.ExecuteReader();
                if (!reader.Read() || reader.GetString(0) != item.VaiTro || reader.GetString(1) != item.TenDangNhap)
                {
                    reader.Close();
                    tx.Rollback();
                    return (false, "Hồ sơ đã thay đổi hoặc không còn tồn tại. Hãy tải lại danh sách.", 0);
                }
                oldPackage = reader.IsDBNull(2) ? "MienPhi" : reader.GetString(2);
                var currentSource = reader.IsDBNull(3) ? "TrungTam" : reader.GetString(3);
                reader.Close();

                if (item.VaiTro == "HocVien")
                {
                    item.NguonTaiKhoan = currentSource == "TrungTam" && item.LoaiHocVien == "TuDo"
                        ? "VangLai" : currentSource;
                    if (currentSource == "TrungTam" && item.LoaiHocVien == "TuDo")
                    {
                        using var classes = new SqlCommand(@"
                            SELECT COUNT(*) FROM HocVien_Lop hl JOIN HocVien hv ON hv.HocVienID=hl.HocVienID
                            WHERE hv.TaiKhoanID=@id", conn, tx);
                        classes.Parameters.AddWithValue("@id", id);
                        if (Convert.ToInt32(classes.ExecuteScalar()) > 0)
                        {
                            tx.Rollback();
                            return (false, "Học viên đang có lớp trung tâm. Hãy rời các lớp trước khi chuyển sang Tự do.", 0);
                        }
                        item.LoaiGoi = "MienPhi";
                    }
                }

                using var account = new SqlCommand(@"
                    UPDATE TaiKhoan SET Email=@email, TrangThai=@status
                    WHERE TaiKhoanID=@id", conn, tx);
                account.Parameters.AddWithValue("@email", item.Email);
                account.Parameters.AddWithValue("@status", item.TrangThai);
                account.Parameters.AddWithValue("@id", id);
                account.ExecuteNonQuery();
                if (!string.IsNullOrEmpty(matKhau))
                {
                    using var password = new SqlCommand("UPDATE TaiKhoan SET MatKhau=@password WHERE TaiKhoanID=@id", conn, tx);
                    password.Parameters.AddWithValue("@password", PasswordHelper.Hash(matKhau));
                    password.Parameters.AddWithValue("@id", id);
                    password.ExecuteNonQuery();
                }
                if (item.VaiTro == "HocVien")
                {
                    using var profile = new SqlCommand(@"
                        UPDATE HocVien SET HoTen=@name,SoDienThoai=@phone,NgaySinh=@birth,
                            LoaiHocVien=@type,LoaiGoi=@package,NguonTaiKhoan=@source WHERE TaiKhoanID=@id", conn, tx);
                    BindStudent(profile, id, item);
                    profile.Parameters.AddWithValue("@source", item.NguonTaiKhoan);
                    if (profile.ExecuteNonQuery() != 1) throw new InvalidOperationException("Không tìm thấy hồ sơ học viên.");
                }
                else
                {
                    using var profile = new SqlCommand(@"
                        UPDATE GiaoVien SET HoTen=@name,SoDienThoai=@phone WHERE TaiKhoanID=@id", conn, tx);
                    BindTeacher(profile, id, item);
                    if (profile.ExecuteNonQuery() != 1) throw new InvalidOperationException("Không tìm thấy hồ sơ giáo viên.");
                }
            }
            if (item.VaiTro == "GiaoVien")
            {
                using var required = new SqlCommand(@"
                    SELECT DISTINCT MonHocID FROM PhanCongGiangDay WHERE GiaoVienID=(SELECT GiaoVienID FROM GiaoVien WHERE TaiKhoanID=@id)
                    UNION SELECT DISTINCT cd.MonHocID FROM CauHoi c JOIN ChuDe cd ON cd.ChuDeID=c.ChuDeID
                    WHERE c.NguoiTaoID=@id", conn, tx);
                required.Parameters.AddWithValue("@id", id);
                using var reader = required.ExecuteReader();
                var requiredIds = new List<int>();
                while (reader.Read()) requiredIds.Add(reader.GetInt32(0));
                reader.Close();
                if (requiredIds.Any(subject => !item.MonHocIds.Contains(subject)))
                {
                    tx.Rollback();
                    return (false, "Không thể bỏ môn đang có câu hỏi hoặc lớp được phân công.", 0);
                }
                using var clearSubjects = new SqlCommand(@"
                    DELETE FROM GiaoVien_MonHoc WHERE GiaoVienID=(SELECT GiaoVienID FROM GiaoVien WHERE TaiKhoanID=@id)", conn, tx);
                clearSubjects.Parameters.AddWithValue("@id", id);
                clearSubjects.ExecuteNonQuery();
                using var saveSubjects = new SqlCommand(@"
                    INSERT INTO GiaoVien_MonHoc(GiaoVienID,MonHocID)
                    SELECT gv.GiaoVienID,@subject FROM GiaoVien gv WHERE gv.TaiKhoanID=@id", conn, tx);
                saveSubjects.Parameters.AddWithValue("@id", id);
                saveSubjects.Parameters.Add("@subject", SqlDbType.Int);
                foreach (var subjectId in item.MonHocIds)
                {
                    saveSubjects.Parameters["@subject"].Value = subjectId;
                    saveSubjects.ExecuteNonQuery();
                }
            }
            using (var extra = new SqlCommand($"UPDATE {item.VaiTro} SET NgaySinh=@birth," +
                string.Join(",", profileFields.Select(f => $"[{f.Key}]=@{f.Key}")) + " WHERE TaiKhoanID=@id", conn, tx))
            {
                extra.Parameters.AddWithValue("@id", id);
                extra.Parameters.AddWithValue("@birth", (object?)item.NgaySinh?.Date ?? DBNull.Value);
                foreach (var field in profileFields)
                    extra.Parameters.AddWithValue("@" + field.Key, string.IsNullOrWhiteSpace(item.HoSo[field.Key]) ? DBNull.Value : item.HoSo[field.Key]);
                extra.ExecuteNonQuery();
            }
            tx.Commit();
            if (item.VaiTro == "HocVien" && oldPackage != "DongPhi" && item.LoaiGoi == "DongPhi")
            {
                try
                {
                    var (sent, emailError) = VipEmailSender.GuiNangVip(item.Email, item.HoTen);
                    return (true, sent ? "Đã lưu hồ sơ và gửi email nâng VIP." : "Đã lưu hồ sơ; chưa gửi được email nâng VIP: " + emailError, id);
                }
                catch (Exception ex)
                {
                    return (true, "Đã lưu hồ sơ; chưa gửi được email nâng VIP: " + ex.Message, id);
                }
            }
            return (true, "Đã lưu hồ sơ.", id);
        }
        catch (SqlException ex)
        {
            try { tx.Rollback(); } catch { }
            return (false, ex.Number is 2601 or 2627
                ? "Tên đăng nhập hoặc email đã tồn tại."
                : "Không lưu được hồ sơ: " + ex.Message, 0);
        }
        catch (Exception ex)
        {
            try { tx.Rollback(); } catch { }
            return (false, "Không lưu được hồ sơ: " + ex.Message, 0);
        }
    }

    private static void BindStudent(SqlCommand cmd, int id, PersonRecord item)
    {
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@name", item.HoTen);
        cmd.Parameters.AddWithValue("@phone", (object?)item.SoDienThoai ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@birth", (object?)item.NgaySinh?.Date ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@type", item.LoaiHocVien);
        cmd.Parameters.AddWithValue("@package", item.LoaiGoi);
    }

    private static void BindTeacher(SqlCommand cmd, int id, PersonRecord item)
    {
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@name", item.HoTen);
        cmd.Parameters.AddWithValue("@phone", (object?)item.SoDienThoai ?? DBNull.Value);
    }
}
