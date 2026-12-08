using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace EdgePad
{
    internal static class SelfTest
    {
        private const int MAX_X = 1800;
        private const int MAX_Y = 1275;

        private static int _pass, _fail;

        public static void Run()
        {
            var sb = new StringBuilder();
            sb.AppendLine("EdgePad 引擎自检 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();

            // A 中部起手 → 整段忽略
            Check(sb, "中部起手下滑不触发", Play(e =>
            {
                Feed(e, 1, 900, 600);
                Feed(e, 1, 900, 800);
                Feed(e, 0, 0, 0);
            }), new string[0]);

            // B 起手中部，划进左边缘再上滑 → 仍不触发（起手锁定）
            Check(sb, "中部起手划进边缘不触发", Play(e =>
            {
                Feed(e, 1, 900, 600);
                Feed(e, 1, 60, 600);
                Feed(e, 1, 60, 480);
                Feed(e, 0, 0, 0);
            }), new string[0]);

            // C 左边缘上滑 → 音量连发 4 档
            Check(sb, "左边缘上滑=音量+ 4 档", Play(e =>
            {
                Feed(e, 1, 50, 700);
                Feed(e, 1, 50, 600);
                Feed(e, 0, 0, 0);
            }), new[] { "L.up", "L.up", "L.up", "L.up" });

            // D 左边缘下滑 → 音量 3 档
            Check(sb, "左边缘下滑=音量- 3 档", Play(e =>
            {
                Feed(e, 1, 50, 600);
                Feed(e, 1, 50, 675);
                Feed(e, 0, 0, 0);
            }), new[] { "L.down", "L.down", "L.down" });

            // E 离散动作（底边缘左滑=后退）只触发一次（锁存）
            Check(sb, "底边缘左滑只触发一次", Play(e =>
            {
                Feed(e, 1, 900, 1260);
                Feed(e, 1, 780, 1258);
                Feed(e, 1, 600, 1258);
                Feed(e, 0, 0, 0);
            }), new[] { "B.left" });

            // E2 视频模式：底边缘左滑改成进度，不再触发原来的后退；关掉后恢复
            VideoMode.Set(true);
            try
            {
                Check(sb, "视频模式下底边缘左滑不触发后退", Play(e =>
                {
                    Feed(e, 1, 900, 1260);
                    Feed(e, 1, 780, 1258);
                    Feed(e, 1, 600, 1258);
                    Feed(e, 0, 0, 0);
                }), new string[0]);
            }
            finally { VideoMode.Set(false); }

            Check(sb, "退出视频模式后底边缘左滑恢复", Play(e =>
            {
                Feed(e, 1, 900, 1260);
                Feed(e, 1, 780, 1258);
                Feed(e, 1, 600, 1258);
                Feed(e, 0, 0, 0);
            }), new[] { "B.left" });

            // F 顶边缘左滑（默认绑定亮度 −，连续动作：135 / 45 = 3 档）
            Check(sb, "顶边缘左滑=亮度- 3 档", Play(e =>
            {
                Feed(e, 1, 900, 20);
                Feed(e, 1, 765, 22);
                Feed(e, 0, 0, 0);
            }), new[] { "T.left", "T.left", "T.left" });

            // F2 顶边缘右滑（默认绑定亮度 +，连续动作：90 / 45 = 2 档）
            Check(sb, "顶边缘右滑=亮度+ 2 档", Play(e =>
            {
                Feed(e, 1, 900, 20);
                Feed(e, 1, 990, 22);
                Feed(e, 0, 0, 0);
            }), new[] { "T.right", "T.right" });

            // G 底边缘右滑
            Check(sb, "底边缘右滑", Play(e =>
            {
                Feed(e, 1, 900, 1260);
                Feed(e, 1, 1020, 1258);
                Feed(e, 0, 0, 0);
            }), new[] { "B.right" });

            // H 竖向边缘上的横向滑动不触发
            Check(sb, "左边缘横向滑动不触发", Play(e =>
            {
                Feed(e, 1, 50, 600);
                Feed(e, 1, 300, 600);
                Feed(e, 0, 0, 0);
            }), new string[0]);

            // I 双指取消
            Check(sb, "双指不触发", Play(e =>
            {
                Feed(e, 2, 50, 700);
                Feed(e, 2, 50, 600);
                Feed(e, 0, 0, 0);
            }), new string[0]);

            // J 抬手后可再次触发
            Check(sb, "抬手后可再次触发", Play(e =>
            {
                Feed(e, 1, 50, 700);
                Feed(e, 1, 50, 600);
                Feed(e, 0, 0, 0);
                Feed(e, 1, 50, 700);
                Feed(e, 1, 50, 600);
                Feed(e, 0, 0, 0);
            }), new[] { "L.up", "L.up", "L.up", "L.up", "L.up", "L.up", "L.up", "L.up" });

            // K 滚动是连续动作：120 单位 / 每档 40 → 3 档
            Check(sb, "右边缘上滑=向上滚动 3 档", Play(e =>
            {
                Feed(e, 1, 1760, 700);
                Feed(e, 1, 1760, 580);
                Feed(e, 0, 0, 0);
            }, s =>
            {
                s.Bindings["R.up"] = Actions.FromPreset("scroll.up");
                s.Bindings["R.down"] = Actions.FromPreset("scroll.down");
            }), new[] { "R.up", "R.up", "R.up" });

            // L 滚动反向
            Check(sb, "右边缘下滑=向下滚动 5 档", Play(e =>
            {
                Feed(e, 1, 1760, 400);
                Feed(e, 1, 1760, 600);
                Feed(e, 0, 0, 0);
            }, s =>
            {
                s.Bindings["R.up"] = Actions.FromPreset("scroll.up");
                s.Bindings["R.down"] = Actions.FromPreset("scroll.down");
            }), new[] { "R.down", "R.down", "R.down", "R.down", "R.down" });

            // N 边缘双击（约 10ms 一帧，模仿真实报文节奏）
            long tn = 1000;
            Check(sb, "左边缘双击触发一次", Play(e =>
            {
                Hold(e, 50, 700, 6, ref tn, 10);
                Lift(e, ref tn, 10);
                tn += 100;
                Hold(e, 50, 700, 6, ref tn, 10);
                Lift(e, ref tn, 10);
            }, null, () => tn), new[] { "L.tap2" });

            // O 单击不触发
            long to = 1000;
            Check(sb, "边缘单击不触发", Play(e =>
            {
                Hold(e, 50, 700, 6, ref to, 10);
                Lift(e, ref to, 10);
            }, null, () => to), new string[0]);

            // P 两次点击间隔过长不触发
            long tp = 1000;
            Check(sb, "双击间隔过长不触发", Play(e =>
            {
                Hold(e, 50, 700, 6, ref tp, 10);
                Lift(e, ref tp, 10);
                tp += 600;
                Hold(e, 50, 700, 6, ref tp, 10);
                Lift(e, ref tp, 10);
            }, null, () => tp), new string[0]);

            // Q 按住超过轻点时长不算双击
            long tq = 1000;
            Check(sb, "长按不算轻点", Play(e =>
            {
                Hold(e, 50, 700, 40, ref tq, 10);
                Lift(e, ref tq, 10);
                tq += 100;
                Hold(e, 50, 700, 6, ref tq, 10);
                Lift(e, ref tq, 10);
            }, null, () => tq), new string[0]);

            // R 拖动后抬手不算轻点
            long tr = 1000;
            Check(sb, "拖动不参与双击判定", Play(e =>
            {
                Hold(e, 900, 1260, 4, ref tr, 10);
                for (int i = 1; i <= 6; i++) { tr += 10; Feed(e, 1, 900 - i * 10, 1260); }
                Lift(e, ref tr, 10);
                tr += 100;
                Hold(e, 900, 1260, 6, ref tr, 10);
                Lift(e, ref tr, 10);
            }, null, () => tr), new string[0]);

            // S 顶边缘双击
            long ts = 1000;
            Check(sb, "顶边缘双击触发一次", Play(e =>
            {
                Hold(e, 900, 20, 6, ref ts, 10);
                Lift(e, ref ts, 10);
                ts += 100;
                Hold(e, 900, 20, 6, ref ts, 10);
                Lift(e, ref ts, 10);
            }, null, () => ts), new[] { "T.tap2" });

            // U 不同量程的触控板（模拟 1024×600 的笔记本精准触摸板）
            Check(sb, "1024x600 触控板左边缘上滑=音量+ 4 档", Play(e =>
            {
                Feed(e, 1, 10, 300, 1024, 600);
                Feed(e, 1, 10, 200, 1024, 600);
                Feed(e, 0, 0, 0, 1024, 600);
            }), new[] { "L.up", "L.up", "L.up", "L.up" });

            // V 不同量程下的边缘比例仍然正确（右下角 5% 处应命中右/底边缘）
            Check(sb, "1024x600 触控板底边缘右滑", Play(e =>
            {
                Feed(e, 1, 500, 590, 1024, 600);
                Feed(e, 1, 620, 592, 1024, 600);
                Feed(e, 0, 0, 0, 1024, 600);
            }), new[] { "B.right" });

            // X 双指滚动之后，单指边缘手势必须仍然生效
            Check(sb, "双指后单指边缘仍可用", Play(e =>
            {
                Feed(e, 2, 900, 600);
                Feed(e, 2, 920, 610);
                Feed(e, 0, 0, 0);
                Feed(e, 1, 50, 700);
                Feed(e, 1, 50, 600);
                Feed(e, 0, 0, 0);
            }), new[] { "L.up", "L.up", "L.up", "L.up" });

            // Y 即使收不到抬手报文，超时后也要恢复
            long ty = 1000;
            Check(sb, "双指后无抬手报文也能恢复", Play(e =>
            {
                Feed(e, 2, 900, 600);
                ty += 150;
                e.Tick();
                Feed(e, 1, 50, 700);
                Feed(e, 1, 50, 600);
                Feed(e, 0, 0, 0);
            }, null, () => ty), new[] { "L.up", "L.up", "L.up", "L.up" });

            // AA 五指拖动移动窗口（质心右移 10% 板宽 → 假屏幕 1000px 的 10% = 100px）
            var dragTarget = new FakeTarget();
            long tdz = 1000;
            CheckBool(sb, "五指拖动移动窗口", () =>
            {
                Play(e =>
                {
                    e.Target = dragTarget;
                    Feed(e, 5, 900, 600); tdz += 10;     // 落下，开始计时
                    tdz += 200;
                    Feed(e, 5, 900, 600);                // 落稳 → 抓窗口
                    tdz += 10;
                    Feed(e, 5, 1080, 600);               // 移动 → 窗口跟手
                    tdz += 10;
                    Feed(e, 0, 0, 0);
                }, null, () => tdz);
                return dragTarget.Captures == 1 && dragTarget.LastX == 200 && dragTarget.LastY == 100;
            }, "抓取=" + dragTarget.Captures + " 移动=" + dragTarget.Moves + " 末位置=(" + dragTarget.LastX + "," + dragTarget.LastY + ")");

            // AA2 五指拖动时指针跟着窗口走：窗口右移 100 → 指针也右移 100，抬手后仍停在窗口里
            var followTarget = new FakeTarget();
            CheckBool(sb, "五指拖动时指针跟随窗口", () =>
            {
                long tfw = 1000;
                Play(e =>
                {
                    e.Target = followTarget;
                    Feed(e, 5, 900, 600); tfw += 10;   // 落下，开始计时
                    tfw += 200;
                    Feed(e, 5, 900, 600); tfw += 10;   // 落稳 → 抓窗口，指针偏移 (200,200)
                    Feed(e, 5, 1080, 600); tfw += 10;  // 窗口右移 100
                    Feed(e, 0, 0, 0);                  // 抬手
                }, null, () => tfw);
                int wl = followTarget.WinX, wt = followTarget.WinY;
                int wr = followTarget.WinX + followTarget.WinW, wb = followTarget.WinY + followTarget.WinH;
                return followTarget.Moves >= 1
                    && followTarget.LastCursorX == 400 && followTarget.LastCursorY == 300
                    && followTarget.LastCursorX >= wl && followTarget.LastCursorX <= wr
                    && followTarget.LastCursorY >= wt && followTarget.LastCursorY <= wb;
            }, "窗口=(" + followTarget.WinX + "," + followTarget.WinY + ") 指针=("
               + followTarget.LastCursorX + "," + followTarget.LastCursorY + ")");

            // AB 松手后停止拖动
            var stopTarget = new FakeTarget();
            CheckBool(sb, "五指松开后停止拖动", () =>
            {
                int before = 0;
                long tst = 1000;
                Play(e =>
                {
                    e.Target = stopTarget;
                    Feed(e, 5, 900, 600); tst += 200;
                    Feed(e, 5, 900, 600); tst += 10;
                    Feed(e, 5, 1080, 600); tst += 10;
                    Feed(e, 0, 0, 0); tst += 10;
                    before = stopTarget.Moves;
                    Feed(e, 3, 300, 300); tst += 10;
                    Feed(e, 3, 1200, 900);
                }, null, () => tst);
                return stopTarget.Moves == before;
            }, "松手后仍在移动 " + stopTarget.Moves + " 次");

            // AC 未绑定时不抓窗口
            var noneTarget = new FakeTarget();
            CheckBool(sb, "未绑定拖动窗口时不抓窗口", () =>
            {
                long tnn = 1000;
                Play(e =>
                {
                    e.Target = noneTarget;
                    e.S.Bindings["PAD.drag"] = Actions.None();
                    Feed(e, 5, 900, 600); tnn += 200;
                    Feed(e, 5, 1080, 600);
                    Feed(e, 0, 0, 0);
                }, null, () => tnn);
                return noneTarget.Captures == 0 && noneTarget.Moves == 0;
            }, "抓取=" + noneTarget.Captures + " 移动=" + noneTarget.Moves);

            // AD 松手吸附
            var snapTarget = new FakeTarget { PendingZone = SnapZone.Left };
            CheckBool(sb, "松手吸附到左半屏", () =>
            {
                long tsp = 1000;
                Play(e =>
                {
                    e.Target = snapTarget;
                    Feed(e, 5, 900, 600); tsp += 200;
                    Feed(e, 5, 900, 600); tsp += 10;
                    Feed(e, 5, 1080, 600);
                    Feed(e, 0, 0, 0);
                }, null, () => tsp);
                return snapTarget.SnapApplies == 1 && snapTarget.AppliedZone == SnapZone.Left;
            }, "吸附次数=" + snapTarget.SnapApplies + " 区域=" + snapTarget.AppliedZone);

            // AE 关闭吸附后不吸附
            var noSnapTarget = new FakeTarget { PendingZone = SnapZone.Maximize };
            CheckBool(sb, "关闭吸附开关后不吸附", () =>
            {
                long tns = 1000;
                Play(e =>
                {
                    e.Target = noSnapTarget;
                    e.S.SnapEdges = false;
                    Feed(e, 5, 900, 600); tns += 200;
                    Feed(e, 5, 900, 600); tns += 10;
                    Feed(e, 5, 1080, 600);
                    Feed(e, 0, 0, 0);
                }, null, () => tns);
                return noSnapTarget.SnapApplies == 0;
            }, "吸附次数=" + noSnapTarget.SnapApplies);

            // AF 五指向内捏合 → 最大化⇄最小化
            var pinchIn = new FakeTarget();
            CheckBool(sb, "五指向内捏合", () =>
            {
                Play(e =>
                {
                    e.Target = pinchIn;
                    FeedSpread(e, 900, 600, 150);
                    FeedSpread(e, 900, 600, 100);   // 间距比 0.67
                    Feed(e, 0, 0, 0);
                }, null, null, false);
                return pinchIn.CycleCalls == 1 && pinchIn.MaxCalls == 0 && pinchIn.Moves == 0;
            }, "切换=" + pinchIn.CycleCalls + " 最大化=" + pinchIn.MaxCalls + " 移动=" + pinchIn.Moves);

            // AG 五指向外捏合 → 最大化
            var pinchOut = new FakeTarget();
            CheckBool(sb, "五指向外捏合", () =>
            {
                Play(e =>
                {
                    e.Target = pinchOut;
                    FeedSpread(e, 900, 600, 150);
                    FeedSpread(e, 900, 600, 260);   // 间距比 1.73
                    Feed(e, 0, 0, 0);
                }, null, null, false);
                return pinchOut.MaxCalls == 1 && pinchOut.CycleCalls == 0 && pinchOut.Moves == 0;
            }, "切换=" + pinchOut.CycleCalls + " 最大化=" + pinchOut.MaxCalls + " 移动=" + pinchOut.Moves);

            // AH 间距不变时仍按拖动处理
            var stillDrag = new FakeTarget();
            CheckBool(sb, "五指平移不误判为捏合", () =>
            {
                long tsl = 1000;
                Play(e =>
                {
                    e.Target = stillDrag;
                    FeedSpread(e, 900, 600, 150); tsl += 200;
                    FeedSpread(e, 900, 600, 152); tsl += 10;   // 落稳，间距几乎不变
                    FeedSpread(e, 1080, 600, 152);             // 平移
                    Feed(e, 0, 0, 0);
                }, null, () => tsl);
                return stillDrag.Moves > 0 && stillDrag.CycleCalls == 0 && stillDrag.MaxCalls == 0;
            }, "移动=" + stillDrag.Moves + " 切换=" + stillDrag.CycleCalls + " 最大化=" + stillDrag.MaxCalls);

            // AI 五指短暂丢指后仍能完成捏合
            var dropTarget = new FakeTarget();
            long tdrop = 1000;
            CheckBool(sb, "五指短暂丢指仍能捏合", () =>
            {
                Play(e =>
                {
                    e.Target = dropTarget;
                    FeedSpread(e, 900, 600, 150); tdrop += 10;
                    Feed(e, 4, 900, 600); tdrop += 20;          // 丢一指 20ms
                    FeedSpread(e, 900, 600, 100); tdrop += 10;  // 间距比 0.67
                    Feed(e, 0, 0, 0);
                }, null, () => tdrop, false);
                return dropTarget.CycleCalls == 1;
            }, "切换=" + dropTarget.CycleCalls);

            // AJ 停用的动作不触发，重新启用后恢复
            Check(sb, "停用的动作不触发", Play(e =>
            {
                e.S.Bindings["L.up"].Enabled = false;
                Feed(e, 1, 50, 700);
                Feed(e, 1, 50, 600);
                Feed(e, 0, 0, 0);

                e.S.Bindings["L.up"].Enabled = true;
                Feed(e, 1, 50, 700);
                Feed(e, 1, 50, 600);
                Feed(e, 0, 0, 0);
            }), new[] { "L.up", "L.up", "L.up", "L.up" });

            // AK 右下角常驻防误触：手掌压住，另一只手仍能划左边缘
            Check(sb, "右下角常驻防误触", Play(e =>
            {
                FeedList(e, 2, 1700, 1150, 50, 700);
                FeedList(e, 2, 1700, 1150, 50, 600);
                FeedList(e, 0, 0, 0);
            }), new[] { "L.up", "L.up", "L.up", "L.up" });

            // AL 右下角里的触点即使移动也仍被忽略
            Check(sb, "右下角内移动也被忽略", Play(e =>
            {
                FeedList(e, 1, 1700, 1150);
                FeedList(e, 1, 1600, 1050);
                FeedList(e, 1, 1500, 950);
                FeedList(e, 0, 0, 0);
            }), new string[0]);

            // AM 右下角之外的整块板都可正常起手
            Check(sb, "右下角之外任意位置可起手", Play(e =>
            {
                FeedList(e, 1, 1000, 1200);   // 底边中段（右下角之外）
                FeedList(e, 1, 900, 1200);
                FeedList(e, 0, 0, 0);
            }), new[] { "B.left" });

            // AN 打字期间：全部手势暂停
            long tty = 1000;
            Check(sb, "打字期间手势全部暂停", Play(e =>
            {
                e.NotifyKeystroke();
                FeedList(e, 1, 50, 700); tty += 100;
                FeedList(e, 1, 50, 600); tty += 100;
                FeedList(e, 0, 0, 0);
            }, null, () => tty), new string[0]);

            // AO 停止打字 0.5s 后恢复正常
            long trs = 1000;
            CheckBool(sb, "停止打字后恢复", () =>
            {
                int fires = 0;
                Play(e =>
                {
                    e.Fired += (k, s) => fires++;
                    e.NotifyKeystroke(); trs += 500;
                    FeedList(e, 1, 50, 700); trs += 10;
                    FeedList(e, 1, 50, 600); trs += 10;
                    FeedList(e, 0, 0, 0);
                }, null, () => trs);
                return fires == 4;
            }, "实际 " + 0);

            // AP 关闭防误触后，右下角也能起手（右边缘默认向上滚动：100 / 40 = 2 档）
            Check(sb, "关闭防误触后右下角可起手", Play(e =>
            {
                e.S.PalmGuard = false;
                FeedList(e, 1, 1700, 1150);
                FeedList(e, 1, 1700, 1050);
                FeedList(e, 0, 0, 0);
            }, null, null), new[] { "R.up", "R.up" });

            // Z 未达阈值不触发（离散动作：底边缘左滑位移 60 < 90）
            Check(sb, "位移不足阈值不触发", Play(e =>
            {
                Feed(e, 1, 900, 1260);
                Feed(e, 1, 840, 1260);
                Feed(e, 0, 0, 0);
            }), new string[0]);

            // BM 左上角双击 → Esc（默认绑定）
            {
                long ttl = 1000;
                var fired = new List<string>();
                CheckBool(sb, "左上角双击 = Esc", () =>
                {
                    fired = Play(e =>
                    {
                        Hold(e, 50, 20, 6, ref ttl, 10); Lift(e, ref ttl, 10);
                        ttl += 100;
                        Hold(e, 50, 20, 6, ref ttl, 10); Lift(e, ref ttl, 10);
                    }, null, () => ttl);
                    return fired.Count == 1 && fired[0] == "TL.tap2";
                }, "实际 " + fired.Count + " 次 [" + string.Join(",", fired) + "]");
            }

            // BN 右上角双击：该角还配了三击，要等三击窗口过期才发
            {
                long ttr = 1000;
                var fired = new List<string>();
                CheckBool(sb, "右上角双击等三击窗口后触发", () =>
                {
                    fired = Play(e =>
                    {
                        Hold(e, 1750, 20, 6, ref ttr, 10); Lift(e, ref ttr, 10);
                        ttr += 100;
                        Hold(e, 1750, 20, 6, ref ttr, 10); Lift(e, ref ttr, 10);
                        ttr += 600;              // 三击窗口过期
                        e.Tick();                // 界面定时器驱动补发
                    }, null, () => ttr);
                    return fired.Count == 1 && fired[0] == "TR.tap2";
                }, "实际 " + fired.Count + " 次 [" + string.Join(",", fired) + "]");
            }

            // BO 右上角三击 → 全屏截图，且不会再多发一次双击
            {
                long ttt = 1000;
                var fired = new List<string>();
                CheckBool(sb, "右上角三击 = 全屏截图", () =>
                {
                    fired = Play(e =>
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            Hold(e, 1750, 20, 6, ref ttt, 10); Lift(e, ref ttt, 10);
                            if (i < 2) ttt += 100;
                        }
                        ttt += 600;
                        e.Tick();
                    }, null, () => ttt);
                    return fired.Count == 1 && fired[0] == "TR.tap3";
                }, "实际 " + fired.Count + " 次 [" + string.Join(",", fired) + "]");
            }

            // BP 角落不抢边缘双击：左上角只出 TL.tap2，左边缘（非角）只出 L.tap2
            {
                long tbp = 1000;
                var fired = new List<string>();
                CheckBool(sb, "角落与边缘双击互不串台", () =>
                {
                    fired = Play(e =>
                    {
                        Hold(e, 50, 20, 6, ref tbp, 10); Lift(e, ref tbp, 10);
                        tbp += 100;
                        Hold(e, 50, 20, 6, ref tbp, 10); Lift(e, ref tbp, 10);
                        tbp += 800;
                        Hold(e, 50, 700, 6, ref tbp, 10); Lift(e, ref tbp, 10);
                        tbp += 100;
                        Hold(e, 50, 700, 6, ref tbp, 10); Lift(e, ref tbp, 10);
                    }, null, () => tbp);
                    return fired.Count == 2 && fired[0] == "TL.tap2" && fired[1] == "L.tap2";
                }, "实际 [" + string.Join(",", fired) + "]");
            }

            // BQ 角落里起手的滑动仍然走边缘手势
            Check(sb, "左上角起手的上滑仍是左边缘", Play(e =>
            {
                Feed(e, 1, 50, 120);
                Feed(e, 1, 50, 20);
                Feed(e, 0, 0, 0);
            }), new[] { "L.up", "L.up", "L.up", "L.up" });

            // BR 默认不绑的右下角：双击什么都不做（右下角在防误触区里，这里关掉防误触单独验证绑定）
            Check(sb, "右下角默认不绑定", Play(e =>
            {
                e.S.PalmGuard = false;
                Feed(e, 1, 1750, 1200); Feed(e, 0, 0, 0);
                Feed(e, 1, 1750, 1200); Feed(e, 0, 0, 0);
            }, null), new string[0]);

            // BS 截屏动作识别：PrtSc 系与框选截图都算“截屏”，其它动作不算
            CheckBool(sb, "截屏动作识别",
                () => Engine.IsScreenshot(Actions.FromPreset("shot.win"))
                   && Engine.IsScreenshot(Actions.FromPreset("shot.full"))
                   && Engine.IsScreenshot(Actions.FromPreset("shot.prt"))
                   && Engine.IsScreenshot(Actions.FromPreset("shot"))          // Win+Shift+S
                   && Engine.IsScreenshot(new ActionSpec { Kind = "keys", Value = "Ctrl+PrtSc" })
                   && !Engine.IsScreenshot(Actions.FromPreset("vol.up"))
                   && !Engine.IsScreenshot(Actions.FromPreset("nav.back"))
                   && !Engine.IsScreenshot(Actions.None())
                   && !Engine.IsScreenshot(null),
                "IsScreenshot 判定不正确");

            // BT 框选截图要单独识别（不能立刻判定“已完成”）
            CheckBool(sb, "框选截图单独识别",
                () => Engine.IsSnipping(Actions.FromPreset("shot"))
                   && !Engine.IsSnipping(Actions.FromPreset("shot.win"))
                   && !Engine.IsSnipping(Actions.FromPreset("shot.prt"))
                   && !Engine.IsSnipping(null),
                "IsSnipping 判定不正确");

            // BU 媒体键识别：上一首/下一首/播放暂停要出回执，其它键不出
            CheckBool(sb, "媒体键识别",
                () => Engine.IsMedia(Actions.FromPreset("media.next"))
                   && Engine.IsMedia(Actions.FromPreset("media.prev"))
                   && Engine.IsMedia(Actions.FromPreset("media.play"))
                   && !Engine.IsMedia(Actions.FromPreset("vol.up"))
                   && !Engine.IsMedia(Actions.FromPreset("shot.win"))
                   && !Engine.IsMedia(Actions.None())
                   && !Engine.IsMedia(null)
                   && Engine.MediaActionName(Actions.FromPreset("media.next")) == "下一首"
                   && Engine.MediaActionName(Actions.FromPreset("media.prev")) == "上一首",
                "IsMedia / MediaActionName 判定不正确");

            // BU2 视频模式预设与开关
            CheckBool(sb, "视频模式预设与开关",
                () =>
                {
                    var v = Actions.FromPreset("video.mode");
                    if (v.Kind != "videomode" || v.Value != "toggle") return false;
                    VideoMode.Set(false);
                    VideoMode.Toggle();
                    bool on = VideoMode.On;
                    VideoMode.Toggle();
                    return on && !VideoMode.On;
                },
                "视频模式预设 / 开关不正确");

            // BU3 视频模式可以当成普通动作绑到任意手势上（这里绑左边缘双击）
            VideoMode.Set(false);
            long tv = 1000;
            Play(e =>
            {
                Hold(e, 50, 700, 6, ref tv, 10);
                Lift(e, ref tv, 10);
                tv += 100;
                Hold(e, 50, 700, 6, ref tv, 10);
                Lift(e, ref tv, 10);
            }, s => s.Set("L.tap2", Actions.FromPreset("video.mode")), () => tv, false);
            CheckBool(sb, "视频模式可绑定手势切换", () => VideoMode.On, "视频模式动作没有切换");
            VideoMode.Set(false);

            // BU4 视频模式 9 分区交互 + 掌托区放行（BR 角落 & R 下半段）
            {
                var vActs = new List<string>();
                Action<string, string> rec = (id, det) => vActs.Add(id);
                VideoMode.ActionExecuted += rec;
                VideoMode.Set(true);
                try
                {
                    long t = 1000;
                    // R 右边缘下半段（处于默认 PalmGuard 内）上滑应放行并调音量
                    Play(e =>
                    {
                        Feed(e, 1, 1720, 1050); t += 20;
                        Feed(e, 1, 1720, 960); t += 20;
                        Feed(e, 0, 0, 0);
                    }, null, () => t, true);

                    // T 顶边缘右滑棘轮倍速
                    Play(e =>
                    {
                        Feed(e, 1, 600, 60); t += 20;
                        Feed(e, 1, 900, 60); t += 20;
                        Feed(e, 0, 0, 0);
                    }, null, () => t, true);

                    // BR 右下角双击（处于默认 PalmGuard 内）应放行并触发下一集
                    t = 2000;
                    Play(e =>
                    {
                        Hold(e, 1720, 1210, 4, ref t, 10);
                        Lift(e, ref t, 10);
                        t += 80;
                        Hold(e, 1720, 1210, 4, ref t, 10);
                        Lift(e, ref t, 10);
                    }, null, () => t, true);

                    // TR 右上角双击应退出视频模式
                    t = 3000;
                    Play(e =>
                    {
                        Hold(e, 1720, 60, 4, ref t, 10);
                        Lift(e, ref t, 10);
                        t += 80;
                        Hold(e, 1720, 60, 4, ref t, 10);
                        Lift(e, ref t, 10);
                    }, null, () => t, true);

                    CheckBool(sb, "视频模式 9 分区与掌托放行",
                        () => vActs.Contains("video.volume")
                           && vActs.Contains("video.speed")
                           && vActs.Contains("video.next")
                           && vActs.Contains("video.exit")
                           && !VideoMode.On,
                        "实际触发=" + string.Join(",", vActs) + " On=" + VideoMode.On);
                }
                finally
                {
                    VideoMode.ActionExecuted -= rec;
                    VideoMode.Set(false);
                }
            }

            // BU5 视频模式多指：双指长按 350ms 临时 2×（抬手恢复）+ 三指右滑切集
            {
                var vActs = new List<string>();
                Action<string, string> rec = (id, det) => vActs.Add(id);
                VideoMode.ActionExecuted += rec;
                VideoMode.Set(true);
                try
                {
                    long t = 1000;
                    Play(e =>
                    {
                        var two = new List<Contact> { new Contact { Id = 1, X = 700, Y = 600 }, new Contact { Id = 2, X = 900, Y = 600 } };
                        e.OnSample(two, 2, 1800, 1275);
                        t += 380;
                        e.OnSample(two, 2, 1800, 1275);
                        t += 20;
                        e.OnSample(new List<Contact>(), 0, 1800, 1275);

                        t += 100;
                        var three0 = new List<Contact> { new Contact { Id = 1, X = 600, Y = 600 }, new Contact { Id = 2, X = 700, Y = 600 }, new Contact { Id = 3, X = 800, Y = 600 } };
                        var three1 = new List<Contact> { new Contact { Id = 1, X = 900, Y = 600 }, new Contact { Id = 2, X = 1000, Y = 600 }, new Contact { Id = 3, X = 1100, Y = 600 } };
                        e.OnSample(three0, 3, 1800, 1275);
                        t += 40;
                        e.OnSample(three1, 3, 1800, 1275);
                        t += 20;
                        e.OnSample(new List<Contact>(), 0, 1800, 1275);
                    }, null, () => t, true);

                    CheckBool(sb, "视频模式双指长按 2× 与三指切集",
                        () => vActs.Contains("video.temp2x.begin")
                           && vActs.Contains("video.temp2x.end")
                           && vActs.Contains("video.next"),
                        "实际触发=" + string.Join(",", vActs));
                }
                finally
                {
                    VideoMode.ActionExecuted -= rec;
                    VideoMode.Set(false);
                }
            }

            // BU6 视频模式播放器识别与 OEM 快捷键解析
            CheckBool(sb, "视频模式播放器策略与 OEM 键映射",
                () =>
                {
                    var prev = VideoMode.ForegroundProcessResolver;
                    try
                    {
                        VideoMode.ForegroundProcessResolver = () => "chrome";
                        bool b1 = VideoMode.DetectPlayer("auto") == VideoPlayerKind.Browser;
                        VideoMode.ForegroundProcessResolver = () => "PotPlayerMini64";
                        bool b2 = VideoMode.DetectPlayer("auto") == VideoPlayerKind.PotPlayer;
                        VideoMode.ForegroundProcessResolver = () => "vlc";
                        bool b3 = VideoMode.DetectPlayer("auto") == VideoPlayerKind.Vlc;
                        VideoMode.ForegroundProcessResolver = () => "mpv";
                        bool b4 = VideoMode.DetectPlayer("auto") == VideoPlayerKind.Mpv;
                        bool keys = KeySender.BuildChord("Shift+.") != null
                                 && KeySender.BuildChord("Shift+,") != null
                                 && KeySender.BuildChord("[") != null
                                 && KeySender.BuildChord("]") != null;
                        return b1 && b2 && b3 && b4 && keys;
                    }
                    finally { VideoMode.ForegroundProcessResolver = prev; }
                },
                "播放器策略或 OEM 快捷键映射异常");

            // NP1 数字小键盘 5×4 网格命中（含双宽 0、双高回车、中心锚点 5、外圈留白死区与右利手布局）
            CheckBool(sb, "数字小键盘 5×4 命中与外圈防误触留白",
                () =>
                {
                    var s = Settings.CreateDefault();
                    s.NumpadMargin = 0.10;
                    s.NumpadRightAlign = false;
                    // 外圈留白区必须返回 null
                    if (NumpadMode.HitTest(0.05, 0.50, s) != null) return false;
                    if (NumpadMode.HitTest(0.95, 0.50, s) != null) return false;
                    if (NumpadMode.HitTest(0.50, 0.04, s) != null) return false;
                    if (NumpadMode.HitTest(0.50, 0.96, s) != null) return false;
                    // 7 (0,0), 5 (1,1), back (4,0), 0 (0..1, 3), enter (4, 2..3), dot (2,3)
                    var k7 = NumpadMode.HitTest(0.18, 0.20, s);
                    var k5 = NumpadMode.HitTest(0.34, 0.40, s);
                    var kBack = NumpadMode.HitTest(0.82, 0.20, s);
                    var k0a = NumpadMode.HitTest(0.18, 0.80, s);
                    var k0b = NumpadMode.HitTest(0.34, 0.80, s);
                    var kEnt1 = NumpadMode.HitTest(0.82, 0.60, s);
                    var kEnt2 = NumpadMode.HitTest(0.82, 0.80, s);
                    var kDot = NumpadMode.HitTest(0.50, 0.80, s);
                    if (k7?.Id != "7" || k5?.Id != "5" || !k5.IsAnchor || kBack?.Id != "back") return false;
                    if (k0a?.Id != "0" || k0b?.Id != "0" || kEnt1?.Id != "enter" || kEnt2?.Id != "enter" || kDot?.Id != "dot") return false;
                    // 右利手靠右布局：左侧 0.15 处应为空，右侧 0.28 处应命中 7
                    s.NumpadRightAlign = true;
                    return NumpadMode.HitTest(0.15, 0.20, s) == null && NumpadMode.HitTest(0.28, 0.20, s)?.Id == "7";
                },
                "5×4 网格坐标映射或留白死区异常");

            // NP2 数字小键盘：抬指确认 + 滑偏修正 + 外圈取消 + 退格长按连发 + 双指滚动放行 + 三指轻拍退出
            {
                var committed = new List<string>();
                Action<string, string> rec = (id, lbl) => committed.Add(id);
                NumpadMode.KeyCommitted += rec;
                NumpadMode.Set(true);
                try
                {
                    long t = 1000;
                    Play(e =>
                    {
                        e.S.NumpadMargin = 0.10;
                        e.S.NumpadRightAlign = false;

                        // 1) 落到 5，滑偏修正到 8，抬指应只提交 8
                        Feed(e, 1, (int)(0.34 * MAX_X), (int)(0.40 * MAX_Y)); t += 20;
                        Feed(e, 1, (int)(0.34 * MAX_X), (int)(0.20 * MAX_Y)); t += 20;
                        Feed(e, 0, 0, 0); t += 50;

                        // 2) 落到 5，滑到外圈留白区松手应取消（不提交）
                        Feed(e, 1, (int)(0.34 * MAX_X), (int)(0.40 * MAX_Y)); t += 20;
                        Feed(e, 1, (int)(0.03 * MAX_X), (int)(0.40 * MAX_Y)); t += 20;
                        Feed(e, 0, 0, 0); t += 50;

                        // 3) 长按退格 > 400ms 自动连发（且抬指不额外多发）
                        int bx = (int)(0.82 * MAX_X), by = (int)(0.20 * MAX_Y);
                        for (int i = 0; i < 12; i++) { Feed(e, 1, bx, by); t += 50; }
                        Feed(e, 0, 0, 0); t += 50;

                        // 4) 落到 1 后转双指（滚动逃生舱）：取消单指，不提交 1
                        Feed(e, 1, (int)(0.18 * MAX_X), (int)(0.60 * MAX_Y)); t += 20;
                        e.OnSample(new List<Contact>
                        {
                            new Contact { Id = 0, X = 600, Y = 500 },
                            new Contact { Id = 1, X = 800, Y = 500 }
                        }, 2, MAX_X, MAX_Y); t += 30;
                        Feed(e, 0, 0, 0); t += 50;

                        // 5) 三指轻拍退出小键盘模式
                        e.OnSample(new List<Contact>
                        {
                            new Contact { Id = 0, X = 600, Y = 600 },
                            new Contact { Id = 1, X = 800, Y = 600 },
                            new Contact { Id = 2, X = 1000, Y = 600 }
                        }, 3, MAX_X, MAX_Y); t += 60;
                        Feed(e, 0, 0, 0);
                    }, null, () => t, true);

                    int backCount = 0;
                    foreach (var k in committed) if (k == "back") backCount++;
                    CheckBool(sb, "数字小键盘滑偏修正/外圈取消/退格连发/双指取消/三指退出",
                        () => committed.Count >= 3 && committed[0] == "8" && !committed.Contains("5")
                           && !committed.Contains("1") && backCount >= 2 && !NumpadMode.On,
                        "实际提交=" + string.Join(",", committed) + " On=" + NumpadMode.On);
                }
                finally
                {
                    NumpadMode.KeyCommitted -= rec;
                    NumpadMode.Set(false);
                }
            }

            // NP3 数字小键盘：动作绑定切换 + 顶边缘横划退出 + 优先级高于边缘手势
            {
                NumpadMode.Set(false);
                try
                {
                    var spec = Actions.FromPreset("numpad.mode");
                    CheckBool(sb, "数字小键盘动作预设 Kind=numpad",
                        () => spec.Kind == "numpad" && spec.Value == "toggle",
                        "Kind=" + spec.Kind + " Value=" + spec.Value);

                    long t = 2000;
                    var fired = Play(e =>
                    {
                        e.S.NumpadMargin = 0.10;
                        NumpadMode.Set(true);
                        // 在左边缘上滑（正常应触发音量+），小键盘模式下不应触发边缘手势
                        Feed(e, 1, 40, 700); t += 20;
                        Feed(e, 1, 40, 500); t += 20;
                        Feed(e, 0, 0, 0); t += 50;

                        // 顶边缘留白区横向划出应退出小键盘模式
                        Feed(e, 1, (int)(0.20 * MAX_X), (int)(0.04 * MAX_Y)); t += 20;
                        Feed(e, 1, (int)(0.55 * MAX_X), (int)(0.04 * MAX_Y)); t += 20;
                        Feed(e, 0, 0, 0);
                    }, s => { }, () => t, true);

                    CheckBool(sb, "数字小键盘优先级高于边缘手势且支持顶边缘横划退出",
                        () => fired.Count == 0 && !NumpadMode.On,
                        "fired=" + fired.Count + " On=" + NumpadMode.On);

                    // 智能防遗忘：物理键盘连续打字自动退出 + 30 秒无操作自动淡出
                    var cfg = Settings.CreateDefault();
                    cfg.NumpadTypingExit = true;
                    cfg.NumpadAutoDim = true;
                    cfg.NumpadAutoExit = false;
                    NumpadMode.Set(true);
                    long kt = Environment.TickCount64 + 500;
                    for (int i = 0; i < 4; i++) { NumpadMode.OnPhysicalKeystroke(kt, cfg); kt += 100; }
                    bool typingExited = !NumpadMode.On;

                    bool sawDimmed = false;
                    Action<NumpadVisualState> onVis = st => { if (st != null && st.Dimmed) sawDimmed = true; };
                    NumpadMode.StateUpdated += onVis;
                    try
                    {
                        NumpadMode.Set(true);
                        long idleNow = Environment.TickCount64 + 31000;
                        NumpadMode.Tick(idleNow, cfg, true);
                    }
                    finally { NumpadMode.StateUpdated -= onVis; }

                    CheckBool(sb, "数字小键盘智能防遗忘（键盘打字退出 + 30s 自动淡出）",
                        () => typingExited && sawDimmed,
                        "typingExited=" + typingExited + " sawDimmed=" + sawDimmed);
                }
                finally { NumpadMode.Set(false); }
            }

            // BU7 浏览器窗口标题识别站点（B站 [ / ] 切集、YouTube Shift+N/P、腾讯视频识别）
            CheckBool(sb, "浏览器站点标题识别与 B 站切集键",
                () =>
                {
                    var prevProc = VideoMode.ForegroundProcessResolver;
                    var prevTitle = VideoMode.ForegroundTitleResolver;
                    var details = new List<string>();
                    Action<string, string> rec = (id, det) => details.Add(id + "=" + det);
                    VideoMode.ActionExecuted += rec;
                    try
                    {
                        VideoMode.ForegroundProcessResolver = () => "msedge";
                        VideoMode.ForegroundTitleResolver = () => "某视频_哔哩哔哩_bilibili - Microsoft Edge";
                        bool s1 = VideoMode.DetectWebSite(VideoPlayerKind.Browser) == VideoWebSite.Bilibili;
                        VideoMode.PrevEpisode("auto", true);
                        VideoMode.NextEpisode("auto", true);

                        VideoMode.ForegroundTitleResolver = () => "测试剧集 - 腾讯视频 - Microsoft Edge";
                        bool s2 = VideoMode.DetectWebSite(VideoPlayerKind.Browser) == VideoWebSite.TencentVideo;

                        VideoMode.ForegroundTitleResolver = () => "Test Video - YouTube - Microsoft Edge";
                        bool s3 = VideoMode.DetectWebSite(VideoPlayerKind.Browser) == VideoWebSite.YouTube;
                        VideoMode.NextEpisode("auto", true);

                        return s1 && s2 && s3
                            && details.Contains("video.prev=Bilibili:[")
                            && details.Contains("video.next=Bilibili:]")
                            && details.Contains("video.next=YouTube:Shift+N");
                    }
                    finally
                    {
                        VideoMode.ActionExecuted -= rec;
                        VideoMode.ForegroundProcessResolver = prevProc;
                        VideoMode.ForegroundTitleResolver = prevTitle;
                    }
                },
                "站点识别或 B 站/YouTube 切集映射异常");

            // BV 双指画 L → PAD.l
            Check(sb, "双指画 L 触发", Play(e =>
            {
                TwoPath(e, 500, 300, 500, 900);       // 向下
                TwoPath(e, 500, 900, 1250, 900);      // 再向右
                Feed(e, 0, 0, 0);
            }), new[] { "PAD.l" });

            // BW 双指画 X（一笔画沙漏）→ PAD.x（默认停用，启用后触发）
            Check(sb, "双指画 X 触发", Play(e =>
            {
                TwoPath(e, 450, 300, 1250, 950);
                TwoPath(e, 1250, 950, 1250, 300);
                TwoPath(e, 1250, 300, 450, 950);
                Feed(e, 0, 0, 0);
            }, s => s.Bindings["PAD.x"].Enabled = true), new[] { "PAD.x" });

            // BX 双指画圈 → PAD.circle（默认留空，这里临时绑一个动作来验证判定）
            Check(sb, "双指画圈触发", Play(e =>
            {
                TwoCircle(e, 900, 640, 320);
                Feed(e, 0, 0, 0);
            }, s => s.Bindings["PAD.circle"] = Actions.FromPreset("desktop")), new[] { "PAD.circle" });

            // BY 双指直线滑动（= 系统滚动）不能误判
            Check(sb, "双指直线滑动不触发", Play(e =>
            {
                TwoPath(e, 500, 700, 1300, 700);
                Feed(e, 0, 0, 0);
            }), new string[0]);

            // BZ 双指捏合（间距变化大）不能误判成轨迹
            Check(sb, "双指捏合不算轨迹", Play(e =>
            {
                for (int i = 0; i < 12; i++)
                {
                    double r = 320 - i * 20;
                    FeedContacts(e, 0, 900 - r, 640, 1, 900 + r, 640);
                }
                Feed(e, 0, 0, 0);
            }), new string[0]);

            // CA 锁屏必须走系统调用（合成的 Win+L 会被系统忽略）
            CheckBool(sb, "锁屏走系统调用",
                () => Engine.IsLockAction(Actions.FromPreset("sys.lock"))
                   && Engine.IsLockAction(new ActionSpec { Kind = "keys", Value = "Win+L" })
                   && !Engine.IsLockAction(Actions.FromPreset("vol.up"))
                   && !Engine.IsLockAction(Actions.FromPreset("win.max"))
                   && !Engine.IsLockAction(null)
                   && Actions.FromPreset("sys.lock").Kind == "syslock",
                "IsLockAction 判定不正确");

            // BJ 伪触点：坐标全 0/全 1 会解成“正好贴着两条边”，必须丢掉
            CheckBool(sb, "伪触点被丢弃",
                () => TouchpadSource.IsPhantom(0, 0, 1800, 1275)
                   && TouchpadSource.IsPhantom(1800, 0, 1800, 1275)
                   && TouchpadSource.IsPhantom(0, 1275, 1800, 1275)
                   && TouchpadSource.IsPhantom(1800, 1275, 1800, 1275)
                   && !TouchpadSource.IsPhantom(900, 0, 1800, 1275)     // 顶边中段是真触摸
                   && !TouchpadSource.IsPhantom(0, 600, 1800, 1275)     // 左边缘中段也是
                   && !TouchpadSource.IsPhantom(5, 4, 1800, 1275),      // 贴着角但没落正
                "IsPhantom 判定不正确");

            // BJ2 非连续 LinkCollection 与多 ReportID 描述符解析（ELAN 等触控板常见偏移）
            CheckBool(sb, "HID 槽位解析支持非连续 LinkCollection 与 ReportID", () =>
            {
                byte[] caps = new byte[72 * 8];
                Action<int, ushort, byte, ushort, ushort, int> put = (idx, up, rid, lc, usage, lmax) =>
                {
                    int o = idx * 72;
                    BitConverter.GetBytes(up).CopyTo(caps, o);
                    caps[o + 2] = rid;
                    BitConverter.GetBytes(lc).CopyTo(caps, o + 6);
                    caps[o + 12] = 0; // isRange = false
                    BitConverter.GetBytes(lmax).CopyTo(caps, o + 44);
                    BitConverter.GetBytes(usage).CopyTo(caps, o + 56);
                };
                put(0, 0x0001, 4, 2, 0x0030, 3200);
                put(1, 0x0001, 4, 2, 0x0031, 2100);
                put(2, 0x000D, 4, 2, 0x0051, 5);
                put(3, 0x000D, 4, 5, 0x0051, 5);
                put(4, 0x000D, 4, 3, 0x0051, 5);
                put(5, 0x000D, 4, 0, 0x0054, 5);   // Contact Count
                put(6, 0x000D, 4, 0, 0x0056, 65535); // Scan Time
                put(7, 0x000D, 4, 5, 0x0051, 5);   // 重复项应去重

                int mx, my;
                bool hasRid, hasCc, hasScan;
                ushort ccLc, scanLc;
                var slots = TouchpadSource.ParseValueCaps(caps, 8, out mx, out my, out hasRid, out hasCc, out ccLc, out hasScan, out scanLc);
                return mx == 3200 && my == 2100
                    && hasRid && hasCc && ccLc == 0 && hasScan && scanLc == 0
                    && slots.Length == 3
                    && slots[0].LinkCollection == 2 && slots[0].ReportId == 4
                    && slots[1].LinkCollection == 3
                    && slots[2].LinkCollection == 5;
            }, "ParseValueCaps 未正确提取非连续 LinkCollection");

            // BJ3 Hybrid 2 槽模式（ELAN0710 等常见）：3 指分 2 包、5 指分 3 包应拼成完整帧
            CheckBool(sb, "Hybrid 2 槽分帧拼包支持 3 指与 5 指", () =>
            {
                var asm = new ContactFrameAssembler();
                List<Contact> f;
                int fcc;

                // 3 指：第 1 包 cc=3 含 2 指 -> 等待
                var p1 = new List<Contact> { new Contact { Id = 0, X = 100, Y = 200 }, new Contact { Id = 1, X = 300, Y = 200 } };
                if (asm.Push(p1, 3, 2, true, 100, 1000, out f, out fcc)) return false;
                // 第 2 包 cc=0 含第 3 指 -> 拼齐输出 3 指
                var p2 = new List<Contact> { new Contact { Id = 2, X = 500, Y = 200 } };
                if (!asm.Push(p2, 0, 2, true, 100, 1001, out f, out fcc)) return false;
                if (f.Count != 3 || fcc != 3 || !asm.SawHybrid) return false;

                // 5 指：分 3 包（2 + 2 + 1）
                if (asm.Push(new List<Contact> { new Contact { Id = 0, X = 10, Y = 10 }, new Contact { Id = 1, X = 20, Y = 10 } }, 5, 2, true, 200, 1010, out f, out fcc)) return false;
                if (asm.Push(new List<Contact> { new Contact { Id = 2, X = 30, Y = 10 }, new Contact { Id = 3, X = 40, Y = 10 } }, 0, 2, true, 200, 1011, out f, out fcc)) return false;
                if (!asm.Push(new List<Contact> { new Contact { Id = 4, X = 50, Y = 10 } }, 0, 2, true, 200, 1012, out f, out fcc)) return false;
                if (f.Count != 5 || fcc != 5) return false;

                // 单指（cc=1 <= 2）：零延迟立即输出
                if (!asm.Push(new List<Contact> { new Contact { Id = 0, X = 60, Y = 60 } }, 1, 2, true, 300, 1020, out f, out fcc)) return false;
                return f.Count == 1 && fcc == 1;
            }, "Hybrid 2 槽拼包结果不正确");

            // BJ4 Hybrid 1 槽模式 + 含抬起触点（Tip=0）+ 丢包超时恢复
            CheckBool(sb, "Hybrid 1 槽含抬起触点与丢包超时恢复", () =>
            {
                var asm = new ContactFrameAssembler();
                List<Contact> f;
                int fcc;

                // 3 指里第 3 根刚抬起（Tip=0）：第 3 包空列表，依然按槽位数收齐，不卡死
                if (asm.Push(new List<Contact> { new Contact { Id = 0, X = 100, Y = 100 } }, 3, 1, true, 50, 2000, out f, out fcc)) return false;
                if (asm.Push(new List<Contact> { new Contact { Id = 1, X = 200, Y = 100 } }, 0, 1, true, 50, 2001, out f, out fcc)) return false;
                if (!asm.Push(new List<Contact>(), 0, 1, true, 50, 2002, out f, out fcc)) return false;
                if (f.Count != 2 || fcc != 3) return false;

                // 丢包后超时（>30ms）收到全抬手 cc=0 -> 丢弃残帧并正常输出空帧
                if (asm.Push(new List<Contact> { new Contact { Id = 0, X = 100, Y = 100 } }, 3, 1, true, 60, 2010, out f, out fcc)) return false;
                if (!asm.Push(new List<Contact>(), 0, 1, true, 61, 2060, out f, out fcc)) return false;
                return f.Count == 0 && fcc == 0;
            }, "Hybrid 1 槽抬起或超时恢复不正确");

            // BJ5 Hybrid 分帧拼包端到端驱动 Engine 三指向内捏合
            CheckBool(sb, "Hybrid 分帧可端到端触发三指手势", () =>
            {
                long th = 5000;
                var asm = new ContactFrameAssembler();
                var fired = Play(e =>
                {
                    Action<double, uint> feedHybrid3 = (radius, scan) =>
                    {
                        var all = new List<Contact>();
                        for (int i = 0; i < 3; i++)
                        {
                            double a = i * 2 * Math.PI / 3;
                            all.Add(new Contact { Id = i, X = 900 + Math.Cos(a) * radius, Y = 640 + Math.Sin(a) * radius });
                        }
                        List<Contact> frame;
                        int fcc;
                        if (asm.Push(new List<Contact> { all[0], all[1] }, 3, 2, true, scan, th, out frame, out fcc))
                            e.OnSample(frame, fcc, MAX_X, MAX_Y);
                        th += 1;
                        if (asm.Push(new List<Contact> { all[2] }, 0, 2, true, scan, th, out frame, out fcc))
                            e.OnSample(frame, fcc, MAX_X, MAX_Y);
                    };

                    for (int step = 0; step < 12; step++)
                    {
                        th += 15;
                        feedHybrid3(260 - step * 14, (uint)(step + 1));
                    }
                    th += 20;
                    e.OnSample(new List<Contact>(), 0, MAX_X, MAX_Y);
                }, s => s.Set("PAD.pinchin3", Actions.FromPreset("win.min")), () => th);

                return fired.Count == 1 && fired[0] == "PAD.pinchin3";
            }, "Hybrid 分帧未能触发三指向内捏合");

            // BK 连续手势抖动：来回反向几次后自动停手，之后不论怎么滑都不再响
            {
                long tbk = 1000;
                int bkFires = 0, bkQuiet = 0;
                CheckBool(sb, "连续手势抖动会自动停手", () =>
                {
                    Play(e =>
                    {
                        e.Fired += (k, s) => bkFires++;
                        Feed(e, 1, 50, 700); tbk += 10;
                        for (int i = 0; i < 20; i++)
                        {
                            tbk += 10;
                            Feed(e, 1, 50, i % 2 == 0 ? 745 : 712);   // 在 +45 / +12 之间来回
                        }
                        bkQuiet = bkFires;
                        for (int i = 0; i < 10; i++)                  // 之后大幅上滑：不该再响
                        {
                            tbk += 10;
                            Feed(e, 1, 50, 745 + i * 30);
                        }
                        Feed(e, 0, 0, 0);
                    }, null, () => tbk);
                    return bkQuiet > 0 && bkFires == bkQuiet;
                }, "抖动期间 " + bkFires + " 次，判定停手后又触发 " + (bkFires - bkQuiet) + " 次");
            }

            // BL 连续手势超过 3 秒不再响应（手掌压着不动也会漂移）
            {
                long tbl = 1000;
                int blFires = 0, blAt3s = 0;
                CheckBool(sb, "连续手势超过 3 秒停手", () =>
                {
                    Play(e =>
                    {
                        e.Fired += (k, s) => blFires++;
                        tbl += 60;
                        Feed(e, 1, 50, 1200);
                        for (int i = 1; i <= 60; i++)          // 60 帧 × 60ms = 3.6 秒
                        {
                            tbl += 60;
                            Feed(e, 1, 50, 1200 - i * 8);
                        }
                        blAt3s = blFires;
                        tbl += 60;
                        Feed(e, 1, 50, 200);                    // 3 秒后再大幅度移动
                        Feed(e, 0, 0, 0);
                    }, null, () => tbl);
                    return blAt3s > 0 && blFires == blAt3s;
                }, "3 秒内 " + blAt3s + " 次，之后又触发 " + (blFires - blAt3s) + " 次");
            }

            // CB 亮度动作识别与默认绑定
            CheckBool(sb, "默认上边缘绑定亮度调节",
                () => Engine.IsBrightness(Settings.CreateDefault().Get("T.left"))
                   && Settings.CreateDefault().Get("T.left").Value == "down"
                   && Engine.IsBrightness(Settings.CreateDefault().Get("T.right"))
                   && Settings.CreateDefault().Get("T.right").Value == "up"
                   && !Engine.IsBrightness(Actions.FromPreset("vol.up")),
                "默认上边缘亮度绑定不正确");

            // CC 三指拖动：绑定拖动窗口后可抓取并移动窗口 + 松手吸附
            var threeWinTarget = new FakeTarget { PendingZone = SnapZone.Right };
            CheckBool(sb, "三指拖动窗口并吸附", () =>
            {
                long t3 = 1000;
                Play(e =>
                {
                    e.Target = threeWinTarget;
                    e.S.Set("PAD.drag3", Actions.FromPreset("windowdrag"));
                    Feed(e, 3, 900, 600); t3 += 80;
                    Feed(e, 3, 900, 600); t3 += 10;
                    Feed(e, 3, 1080, 600); t3 += 10;
                    Feed(e, 0, 0, 0);
                }, null, () => t3);
                return threeWinTarget.Captures == 1 && threeWinTarget.LastX == 200 && threeWinTarget.LastY == 100
                    && threeWinTarget.SnapApplies == 1 && threeWinTarget.AppliedZone == SnapZone.Right;
            }, "抓取=" + threeWinTarget.Captures + " 位置=(" + threeWinTarget.LastX + "," + threeWinTarget.LastY + ") 吸附=" + threeWinTarget.SnapApplies);

            // CC2 三指拖动时指针跟着窗口走（窗口右移 100 → 指针也右移 100）
            var follow3Target = new FakeTarget();
            CheckBool(sb, "三指拖动时指针跟随窗口", () =>
            {
                long tf3 = 1000;
                Play(e =>
                {
                    e.Target = follow3Target;
                    e.S.Set("PAD.drag3", Actions.FromPreset("windowdrag"));
                    Feed(e, 3, 900, 600); tf3 += 80;
                    Feed(e, 3, 900, 600); tf3 += 10;
                    Feed(e, 3, 1080, 600); tf3 += 10;
                    Feed(e, 0, 0, 0);
                }, null, () => tf3);
                return follow3Target.Moves >= 1
                    && follow3Target.LastCursorX == 400 && follow3Target.LastCursorY == 300
                    && follow3Target.LastCursorX <= follow3Target.WinX + follow3Target.WinW;
            }, "窗口=(" + follow3Target.WinX + "," + follow3Target.WinY + ") 指针=("
               + follow3Target.LastCursorX + "," + follow3Target.LastCursorY + ")");

            // CC3 边缘滑动不移动指针（与拖动窗口的跟随互不影响）
            var edgeCursorTarget = new FakeTarget();
            var edgeFired = Play(e =>
            {
                e.Target = edgeCursorTarget;
                Feed(e, 1, 50, 700);
                Feed(e, 1, 50, 600);
                Feed(e, 0, 0, 0);
            });
            CheckBool(sb, "边缘滑动不移动指针", () => edgeFired.Count == 4 && edgeCursorTarget.SetCursorCalls == 0,
                "触发=" + edgeFired.Count + " 次，设指针 " + edgeCursorTarget.SetCursorCalls + " 次");

            // CC4 最大化窗口还原后指针在窗口外：起拖时先夹回窗口内
            var clampTarget = new FakeTarget { CursorX0 = 900, CursorY0 = 700 };
            CheckBool(sb, "指针在窗口外时起拖先夹回窗口内", () =>
            {
                long tcl = 1000;
                Play(e =>
                {
                    e.Target = clampTarget;
                    e.S.Set("PAD.drag3", Actions.FromPreset("windowdrag"));
                    Feed(e, 3, 900, 600); tcl += 80;
                    Feed(e, 3, 900, 600); tcl += 10;
                    Feed(e, 0, 0, 0);
                }, null, () => tcl);
                return clampTarget.LastCursorX >= clampTarget.WinX
                    && clampTarget.LastCursorX <= clampTarget.WinX + clampTarget.WinW
                    && clampTarget.LastCursorY >= clampTarget.WinY
                    && clampTarget.LastCursorY <= clampTarget.WinY + clampTarget.WinH;
            }, "指针=(" + clampTarget.LastCursorX + "," + clampTarget.LastCursorY + ") 窗口=("
               + clampTarget.WinX + "," + clampTarget.WinY + "," + clampTarget.WinW + "×" + clampTarget.WinH + ")");

            // CC5 吸附后指针仍落在吸附后的窗口里
            var snapFollowTarget = new FakeTarget { PendingZone = SnapZone.Right };
            CheckBool(sb, "吸附后指针仍在窗口里", () =>
            {
                long tsf = 1000;
                Play(e =>
                {
                    e.Target = snapFollowTarget;
                    e.S.Set("PAD.drag3", Actions.FromPreset("windowdrag"));
                    Feed(e, 3, 900, 600); tsf += 80;
                    Feed(e, 3, 900, 600); tsf += 10;
                    Feed(e, 3, 1080, 600); tsf += 10;
                    Feed(e, 0, 0, 0);
                }, null, () => tsf);
                return snapFollowTarget.SnapApplies == 1
                    && snapFollowTarget.LastCursorX >= snapFollowTarget.WinX
                    && snapFollowTarget.LastCursorX <= snapFollowTarget.WinX + snapFollowTarget.WinW;
            }, "吸附=" + snapFollowTarget.SnapApplies + " 指针=("
               + snapFollowTarget.LastCursorX + "," + snapFollowTarget.LastCursorY + ")");

            // CD 三指拖动：绑定模拟左键拖拽（按下 → 移动 → 抬手接力超时后抬起）
            var threeMouseTarget = new FakeTarget();
            CheckBool(sb, "三指模拟左键拖拽", () =>
            {
                long t3m = 1000;
                Play(e =>
                {
                    e.Target = threeMouseTarget;
                    e.S.Set("PAD.drag3", Actions.FromPreset("mousedrag"));
                    Feed(e, 3, 900, 600); t3m += 80;
                    Feed(e, 3, 900, 600); t3m += 10;
                    Feed(e, 3, 1080, 727.5); t3m += 10;
                    Feed(e, 0, 0, 0);
                    t3m += Engine.MouseDragRelayMs + 20;
                    e.Tick();
                }, null, () => t3m);
                return threeMouseTarget.MouseDowns == 1 && threeMouseTarget.MouseUps == 1
                    && threeMouseTarget.MouseMoves == 1 && threeMouseTarget.LastMouseX > 400 && threeMouseTarget.LastMouseY > 400;
            }, "down=" + threeMouseTarget.MouseDowns + " up=" + threeMouseTarget.MouseUps
               + " moves=" + threeMouseTarget.MouseMoves + " pos=(" + threeMouseTarget.LastMouseX + "," + threeMouseTarget.LastMouseY + ")");

            // CD2 模拟左键拖拽指针加速度：相同触控板位移下，快速滑动比慢速微调走得更远
            var slowDragTarget = new FakeTarget { CursorX0 = 100, CursorY0 = 100 };
            var fastDragTarget = new FakeTarget { CursorX0 = 100, CursorY0 = 100 };
            CheckBool(sb, "模拟左键拖拽速度加速度曲线", () =>
            {
                long ts = 1000;
                Play(e =>
                {
                    e.Target = slowDragTarget;
                    e.S.Set("PAD.drag3", Actions.FromPreset("mousedrag"));
                    Feed(e, 3, 360, 600); ts += 80;
                    Feed(e, 3, 360, 600);
                    // 慢速移动 20% 板宽（360px 触控板距离，分 40 帧共 1600ms）
                    for (int i = 1; i <= 40; i++) { ts += 40; Feed(e, 3, 360 + i * 9.0, 600); }
                    Feed(e, 0, 0, 0);
                    ts += Engine.MouseDragRelayMs + 20;
                    e.Tick();
                }, null, () => ts);

                long tf = 1000;
                Play(e =>
                {
                    e.Target = fastDragTarget;
                    e.S.Set("PAD.drag3", Actions.FromPreset("mousedrag"));
                    Feed(e, 3, 360, 600); tf += 80;
                    Feed(e, 3, 360, 600);
                    // 快速移动相同 20% 板宽（360px 触控板距离，分 10 帧共 80ms）
                    for (int i = 1; i <= 10; i++) { tf += 8; Feed(e, 3, 360 + i * 36.0, 600); }
                    Feed(e, 0, 0, 0);
                    tf += Engine.MouseDragRelayMs + 20;
                    e.Tick();
                }, null, () => tf);

                int slowDx = slowDragTarget.LastMouseX - 100;
                int fastDx = fastDragTarget.LastMouseX - 100;
                return slowDragTarget.MouseUps == 1 && fastDragTarget.MouseUps == 1
                    && slowDx > 80 && slowDx < 200
                    && fastDx > slowDx * 2;
            }, "慢速dx=" + (slowDragTarget.LastMouseX - 100) + " 快速dx=" + (fastDragTarget.LastMouseX - 100));

            // CD3 模拟左键拖拽抬手接力（小触控板长距离续拖）与按键立即释放
            var relayTarget = new FakeTarget { CursorX0 = 100, CursorY0 = 200 };
            var keyBreakTarget = new FakeTarget { CursorX0 = 100, CursorY0 = 200 };
            CheckBool(sb, "模拟左键拖拽抬手接力续拖与按键立即释放", () =>
            {
                int midX = 0;
                int upDuringRelay = -1;
                long tr = 1000;
                Play(e =>
                {
                    e.Target = relayTarget;
                    e.S.Set("PAD.drag3", Actions.FromPreset("mousedrag"));
                    // 第一段拖到右侧边缘
                    Feed(e, 3, 900, 600); tr += 80;
                    Feed(e, 3, 900, 600);
                    for (int i = 1; i <= 10; i++) { tr += 16; Feed(e, 3, 900 + i * 45.0, 600); }
                    midX = relayTarget.LastMouseX;
                    // 抬手后 180ms 内（小于接力窗口）移回左侧重新三指落板续拖
                    tr += 10; Feed(e, 0, 0, 0);
                    tr += 180; e.Tick();
                    upDuringRelay = relayTarget.MouseUps;
                    // 模拟 1→2→3 陆续落板过渡（30ms 内）
                    Feed(e, 1, 300, 600); tr += 15;
                    Feed(e, 2, 300, 600); tr += 15;
                    Feed(e, 3, 300, 600);
                    for (int i = 1; i <= 10; i++) { tr += 16; Feed(e, 3, 300 + i * 45.0, 600); }
                    tr += 10; Feed(e, 0, 0, 0);
                    tr += Engine.MouseDragRelayMs + 20;
                    e.Tick();
                }, null, () => tr);

                // 按键打断（例如选完字立刻按 Ctrl+C）：不等待接力超时，立即释放左键
                long tk = 1000;
                Play(e =>
                {
                    e.Target = keyBreakTarget;
                    e.S.Set("PAD.drag3", Actions.FromPreset("mousedrag"));
                    Feed(e, 3, 600, 600); tk += 80;
                    Feed(e, 3, 600, 600); tk += 16;
                    Feed(e, 3, 780, 600); tk += 16;
                    Feed(e, 0, 0, 0);
                    tk += 30;
                    e.NotifyKeystroke();
                }, null, () => tk);

                return relayTarget.MouseDowns == 1 && upDuringRelay == 0 && relayTarget.MouseUps == 1
                    && relayTarget.LastMouseX > midX + 100
                    && keyBreakTarget.MouseDowns == 1 && keyBreakTarget.MouseUps == 1;
            }, "接力down=" + relayTarget.MouseDowns + " up=" + relayTarget.MouseUps
               + " x=" + relayTarget.LastMouseX + " 按键释放up=" + keyBreakTarget.MouseUps);

            // CE 三指拖动：绑定普通快捷键动作，拖过阈值触发一次
            {
                long t3k = 1000;
                var fired3 = Play(e =>
                {
                    e.S.Set("PAD.drag3", Actions.FromPreset("taskview"));
                    Feed(e, 3, 900, 600); t3k += 80;
                    Feed(e, 3, 900, 600); t3k += 10;
                    Feed(e, 3, 1100, 600); t3k += 10;
                    Feed(e, 3, 1300, 600); t3k += 10;
                    Feed(e, 0, 0, 0);
                }, null, () => t3k);
                Check(sb, "三指拖动绑定快捷键只触发一次", fired3, new[] { "PAD.drag3" });
            }

            // CF 三指向内捏合（默认未绑定，绑定后触发）
            var pinchIn3 = new FakeTarget();
            CheckBool(sb, "三指向内捏合", () =>
            {
                Play(e =>
                {
                    e.Target = pinchIn3;
                    e.S.Set("PAD.pinchin3", Actions.FromPreset("wincycle"));
                    FeedSpread3(e, 900, 600, 180);
                    FeedSpread3(e, 900, 600, 110);   // 间距比 0.61
                    Feed(e, 0, 0, 0);
                }, null, null, false);
                return pinchIn3.CycleCalls == 1 && pinchIn3.MaxCalls == 0 && pinchIn3.Moves == 0;
            }, "切换=" + pinchIn3.CycleCalls + " 最大化=" + pinchIn3.MaxCalls + " 移动=" + pinchIn3.Moves);

            // CG 三指向外捏合（默认未绑定，绑定后触发）
            var pinchOut3 = new FakeTarget();
            CheckBool(sb, "三指向外捏合", () =>
            {
                Play(e =>
                {
                    e.Target = pinchOut3;
                    e.S.Set("PAD.pinchout3", Actions.FromPreset("winmaxwin"));
                    FeedSpread3(e, 900, 600, 140);
                    FeedSpread3(e, 900, 600, 240);   // 间距比 1.71
                    Feed(e, 0, 0, 0);
                }, null, null, false);
                return pinchOut3.MaxCalls == 1 && pinchOut3.CycleCalls == 0 && pinchOut3.Moves == 0;
            }, "切换=" + pinchOut3.CycleCalls + " 最大化=" + pinchOut3.MaxCalls + " 移动=" + pinchOut3.Moves);

            // CH 三指平移不误判为捏合
            var stillDrag3 = new FakeTarget();
            CheckBool(sb, "三指平移不误判为捏合", () =>
            {
                long t3s = 1000;
                Play(e =>
                {
                    e.Target = stillDrag3;
                    e.S.Set("PAD.drag3", Actions.FromPreset("windowdrag"));
                    e.S.Set("PAD.pinchin3", Actions.FromPreset("wincycle"));
                    e.S.Set("PAD.pinchout3", Actions.FromPreset("winmaxwin"));
                    FeedSpread3(e, 900, 600, 160); t3s += 80;
                    FeedSpread3(e, 900, 600, 162); t3s += 10;
                    FeedSpread3(e, 1080, 600, 162);
                    Feed(e, 0, 0, 0);
                }, null, () => t3s);
                return stillDrag3.Moves > 0 && stillDrag3.CycleCalls == 0 && stillDrag3.MaxCalls == 0;
            }, "移动=" + stillDrag3.Moves + " 切换=" + stillDrag3.CycleCalls + " 最大化=" + stillDrag3.MaxCalls);

            // CI 三指识别标示与默认留空
            CheckBool(sb, "三指手势默认留空且带冲突标记",
                () => BindingDefs.IsThreeFinger("PAD.drag3")
                   && BindingDefs.IsThreeFinger("PAD.pinchin3")
                   && BindingDefs.IsThreeFinger("PAD.pinchout3")
                   && !BindingDefs.IsThreeFinger("PAD.drag")
                   && !BindingDefs.IsThreeFinger("T.left")
                   && Settings.CreateDefault().Get("PAD.drag3").Kind == "none"
                   && Settings.CreateDefault().Get("PAD.pinchin3").Kind == "none"
                   && Settings.CreateDefault().Get("PAD.pinchout3").Kind == "none",
                "三指默认或 IsThreeFinger 判定不正确");

            // CJ 三指拖动折返且中途手指大幅收拢，不能误触发三指捏合
            var drag3Back = new FakeTarget();
            CheckBool(sb, "三指拖动折返且手指收拢不误触发捏合", () =>
            {
                long t3b = 1000;
                Play(e =>
                {
                    e.Target = drag3Back;
                    e.S.Set("PAD.drag3", Actions.FromPreset("windowdrag"));
                    e.S.Set("PAD.pinchin3", Actions.FromPreset("wincycle"));
                    e.S.Set("PAD.pinchout3", Actions.FromPreset("winmaxwin"));
                    FeedSpread3(e, 900, 600, 160); t3b += 80;
                    FeedSpread3(e, 900, 600, 160); t3b += 10;
                    FeedSpread3(e, 1120, 600, 160); t3b += 10;  // 拖出去
                    FeedSpread3(e, 910, 600, 95);   t3b += 10;  // 拖回起点附近且指距骤减 40%
                    Feed(e, 0, 0, 0);
                }, null, () => t3b, false);
                return drag3Back.Moves >= 2 && drag3Back.CycleCalls == 0 && drag3Back.MaxCalls == 0;
            }, "移动=" + drag3Back.Moves + " 切换=" + drag3Back.CycleCalls + " 最大化=" + drag3Back.MaxCalls);

            // CK 五指拖动折返且中途手指大幅张开，不能误触发五指捏合
            var drag5Back = new FakeTarget();
            CheckBool(sb, "五指拖动折返且手指张开不误触发捏合", () =>
            {
                long t5b = 1000;
                Play(e =>
                {
                    e.Target = drag5Back;
                    FeedSpread(e, 900, 600, 150); t5b += 160;
                    FeedSpread(e, 900, 600, 150); t5b += 10;
                    FeedSpread(e, 1120, 600, 150); t5b += 10;   // 拖出去
                    FeedSpread(e, 910, 600, 240);  t5b += 10;   // 拖回起点附近且指距骤增 60%
                    Feed(e, 0, 0, 0);
                }, null, () => t5b, false);
                return drag5Back.Moves >= 2 && drag5Back.CycleCalls == 0 && drag5Back.MaxCalls == 0;
            }, "移动=" + drag5Back.Moves + " 切换=" + drag5Back.CycleCalls + " 最大化=" + drag5Back.MaxCalls);

            // CL 起手快速拖动带轻微手指变形（平移主导形变），不能误触发捏合
            var fastDrag3 = new FakeTarget();
            CheckBool(sb, "拖动起手平移主导时不误触发捏合", () =>
            {
                long tfd = 1000;
                Play(e =>
                {
                    e.Target = fastDrag3;
                    e.S.Set("PAD.drag3", Actions.FromPreset("windowdrag"));
                    e.S.Set("PAD.pinchin3", Actions.FromPreset("wincycle"));
                    e.S.Set("PAD.pinchout3", Actions.FromPreset("winmaxwin"));
                    FeedSpread3(e, 900, 600, 120); tfd += 30;
                    FeedSpread3(e, 975, 600, 148); tfd += 50;   // 平移 0.042 同时轻微张开
                    FeedSpread3(e, 1080, 600, 155); tfd += 10;  // 落稳起拖
                    FeedSpread3(e, 1180, 600, 155); tfd += 10;  // 持续跟手移动
                    Feed(e, 0, 0, 0);
                }, null, () => tfd, false);
                return fastDrag3.Moves >= 1 && fastDrag3.CycleCalls == 0 && fastDrag3.MaxCalls == 0;
            }, "移动=" + fastDrag3.Moves + " 切换=" + fastDrag3.CycleCalls + " 最大化=" + fastDrag3.MaxCalls);

            // CM 停用五指捏合后，五指收缩不能打断五指拖动
            var drag5NoPinch = new FakeTarget();
            CheckBool(sb, "停用五指捏合时不打断五指拖动", () =>
            {
                long tnp = 1000;
                Play(e =>
                {
                    e.Target = drag5NoPinch;
                    e.S.Bindings["PAD.pinchin"].Enabled = false;
                    e.S.Bindings["PAD.pinchout"].Enabled = false;
                    FeedSpread(e, 900, 600, 180); tnp += 160;
                    FeedSpread(e, 900, 600, 100); tnp += 10;   // 大幅收缩但捏合已停用
                    FeedSpread(e, 1080, 600, 100); tnp += 10;
                    Feed(e, 0, 0, 0);
                }, null, () => tnp, false);
                return drag5NoPinch.Moves >= 1 && drag5NoPinch.CycleCalls == 0 && drag5NoPinch.MaxCalls == 0;
            }, "移动=" + drag5NoPinch.Moves + " 切换=" + drag5NoPinch.CycleCalls);

            // CM2 三指与五指模拟中键拖拽（CAD 平移场景）
            var midDrag3 = new FakeTarget();
            CheckBool(sb, "三指模拟中键拖拽", () =>
            {
                long tm3 = 1000;
                Play(e =>
                {
                    e.Target = midDrag3;
                    e.S.Set("PAD.drag3", Actions.FromPreset("middledrag"));
                    FeedSpread3(e, 900, 600, 140); tm3 += 80;
                    FeedSpread3(e, 900, 600, 140); tm3 += 10;
                    FeedSpread3(e, 1080, 720, 140); tm3 += 10;
                    Feed(e, 0, 0, 0);
                    tm3 += Engine.MouseDragRelayMs + 20;
                    e.Tick();
                }, null, () => tm3, false);
                return midDrag3.MiddleMouseDowns == 1 && midDrag3.MiddleMouseUps == 1
                    && midDrag3.MouseDowns == 0 && midDrag3.MouseMoves >= 1;
            }, "中键按下=" + midDrag3.MiddleMouseDowns + " 抬起=" + midDrag3.MiddleMouseUps + " 移动=" + midDrag3.MouseMoves);

            var midDrag5 = new FakeTarget();
            CheckBool(sb, "五指模拟中键拖拽", () =>
            {
                long tm5 = 1000;
                Play(e =>
                {
                    e.Target = midDrag5;
                    e.S.Set("PAD.drag", Actions.FromPreset("middledrag"));
                    FeedSpread(e, 900, 600, 150); tm5 += 160;
                    FeedSpread(e, 900, 600, 150); tm5 += 10;
                    FeedSpread(e, 1080, 720, 150); tm5 += 10;
                    Feed(e, 0, 0, 0);
                    tm5 += Engine.MouseDragRelayMs + 20;
                    e.Tick();
                }, null, () => tm5, false);
                return midDrag5.MiddleMouseDowns == 1 && midDrag5.MiddleMouseUps == 1
                    && midDrag5.MouseDowns == 0 && midDrag5.MouseMoves >= 1;
            }, "中键按下=" + midDrag5.MiddleMouseDowns + " 抬起=" + midDrag5.MiddleMouseUps + " 移动=" + midDrag5.MouseMoves);

            // CM3 模拟鼠标中键点击可自由映射且在手势方案导入导出中保留
            CheckBool(sb, "模拟鼠标中键点击映射与方案保留", () =>
            {
                long tmc = 1000;
                var fired = Play(e =>
                {
                    Hold(e, 50, 600, 2, ref tmc, 10);
                    Lift(e, ref tmc, 20);
                    tmc += 100;
                    Hold(e, 50, 600, 2, ref tmc, 10);
                    Lift(e, ref tmc, 20);
                }, s => s.Set("L.tap2", Actions.FromPreset("middleclick")), () => tmc);

                var s1 = Settings.CreateDefault();
                s1.Set("L.tap2", Actions.FromPreset("middleclick"));
                s1.Set("PAD.drag3", Actions.FromPreset("middledrag"));
                string json = GestureProfile.FromSettings(s1).ToJson();
                var parsed = GestureProfile.Parse(json);
                if (parsed == null) return false;
                var s2 = Settings.CreateDefault();
                parsed.ApplyTo(s2);
                return fired.Count == 1 && fired[0] == "L.tap2"
                    && s2.Get("L.tap2").Kind == "middleclick"
                    && s2.Get("PAD.drag3").Kind == "middledrag";
            }, "middleclick 触发或方案序列化异常");

            // CM4 开机自启默认开启，用户关闭并保存后重新加载保持关闭
            CheckBool(sb, "开机自启默认开启且可持久化关闭", () =>
            {
                var def = Settings.CreateDefault();
                if (!def.StartWithWindows) return false;
                string tmp = Path.Combine(Path.GetTempPath(), "edgepad_autostart_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    def.StartWithWindows = false;
                    def.Save(tmp);
                    var reloaded = Settings.Load(tmp);
                    return !reloaded.StartWithWindows;
                }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            }, "StartWithWindows 默认值或持久化关闭异常");

            // CN 晃动放大光标：快速大幅左右折返 4 次触发
            CheckBool(sb, "快速晃动鼠标触发放大定位", () =>
            {
                var sd = new ShakeDetector();
                long t = 1000;
                bool fired = false;
                int[] xs = { 500, 680, 480, 690, 470, 680, 490 };
                foreach (var x in xs)
                {
                    if (sd.Feed(x, 400, t)) fired = true;
                    t += 55;
                }
                return fired && sd.IsActive(t);
            }, "快速左右晃动未触发放大");

            // CN2 日常轻度弧线/斜向移动（双轴各 1~2 次折返）不误触发
            CheckBool(sb, "日常弧线斜向移动不误触发放大", () =>
            {
                var sd = new ShakeDetector();
                long t = 1000;
                int[,] pts = { { 500, 400 }, { 580, 460 }, { 520, 410 }, { 590, 470 }, { 540, 430 } };
                for (int i = 0; i < pts.GetLength(0); i++)
                {
                    if (sd.Feed(pts[i, 0], pts[i, 1], t)) return false;
                    t += 70;
                }
                return !sd.IsActive(t);
            }, "日常轻度弧线移动误触发了放大");

            // CO 单向快速甩动（无折返）不能误触发
            CheckBool(sb, "单向快速甩鼠标不误触发放大", () =>
            {
                var sd = new ShakeDetector();
                long t = 1000;
                for (int i = 0; i < 15; i++)
                {
                    if (sd.Feed(100 + i * 160, 400, t)) return false;
                    t += 16;
                }
                return !sd.IsActive(t);
            }, "单向移动误触发了放大");

            // CP 慢速来回移动（超出速度窗）不能误触发
            CheckBool(sb, "慢速来回移动不误触发放大", () =>
            {
                var sd = new ShakeDetector();
                long t = 1000;
                int[] xs = { 500, 620, 480, 630, 470, 610 };
                foreach (var x in xs)
                {
                    if (sd.Feed(x, 400, t)) return false;
                    t += 400;
                }
                return !sd.IsActive(t);
            }, "慢速移动误触发了放大");

            // CQ 原地微小抖动不能误触发
            CheckBool(sb, "微小抖动不误触发放大", () =>
            {
                var sd = new ShakeDetector();
                long t = 1000;
                for (int i = 0; i < 12; i++)
                {
                    if (sd.Feed(500 + (i % 2 == 0 ? 10 : -10), 400, t)) return false;
                    t += 20;
                }
                return !sd.IsActive(t);
            }, "微小抖动误触发了放大");

            // CR 停止晃动超过保持时间后自动收回
            CheckBool(sb, "停止晃动后自动收回放大", () =>
            {
                var sd = new ShakeDetector();
                long t = 1000;
                int[] xs = { 500, 680, 480, 690, 470, 680, 490 };
                foreach (var x in xs) { sd.Feed(x, 400, t); t += 55; }
                return sd.IsActive(t) && !sd.IsActive(t + 500);
            }, "停止晃动后未正确收回");

            // ---- 圆盘菜单（RadialMenuMode）核心自检 ----
            CheckBool(sb, "圆盘：应用级优先级 + 槽位级继承（Excel）", () =>
            {
                var rs = RadialSettings.CreateDefault();
                var m = rs.ResolveFor("EXCEL.EXE", "Book1 - Excel");
                return m.ProfileName == "Excel"
                    && m.Sectors[0].Item.Label == "粘贴数值" && !m.Sectors[0].Inherited
                    && m.Sectors[4].Item.Label == "撤销" && m.Sectors[4].Inherited;
            }, "Excel 规则未正确覆盖或继承通用槽位");

            CheckBool(sb, "圆盘：WPS 整合模式按标题准确区分表格/演示/文字/PDF", () =>
            {
                var rs = RadialSettings.CreateDefault();
                var mXls = rs.ResolveFor("wps.exe", "销售报表.xlsx - WPS Office");
                var mEt = rs.ResolveFor("wps.exe", "工作簿1 - WPS 表格");
                var mPpt = rs.ResolveFor("wps.exe", "年度汇报.pptx - WPS Office");
                var mWpp = rs.ResolveFor("wps.exe", "演示文稿1 - WPS 演示");
                var mDoc = rs.ResolveFor("wps.exe", "项目方案.docx - WPS Office");
                var mNet = rs.ResolveFor("wps.exe", "ASP.NET 架构文档.docx - WPS Office");
                var mPdf = rs.ResolveFor("wps.exe", "电子发票.pdf - WPS Office");
                return mXls.ProfileName == "Excel"
                    && mEt.ProfileName == "Excel"
                    && mPpt.ProfileName == "PowerPoint"
                    && mPpt.Sectors[2].Item.Children.Count >= 2
                    && mPpt.Sectors[2].Item.Children[1].Label == "退出放映"
                    && mPpt.Sectors[2].Item.Children[1].Action.Value == "Esc"
                    && mWpp.ProfileName == "PowerPoint"
                    && mDoc.ProfileName == "Word"
                    && mNet.ProfileName == "Word"
                    && mPdf.ProfileName == "通用";
            }, "WPS 整合模式未能按标题区分表格/演示/文字/PDF");

            CheckBool(sb, "圆盘：底边缘中段单指静止长按呼出 + 第二指上滑选内环执行", () =>
            {
                RadialMenuMode.ResetAll();
                ForegroundApp.ProcessResolver = () => "notepad";
                ForegroundApp.TitleResolver = () => "无标题 - 记事本";
                var executed = new List<string>();
                Action<string, string, ActionSpec> onExec = (p, l, sp) => executed.Add(p + ":" + l);
                RadialMenuMode.ActionExecuted += onExec;
                try
                {
                    long t = 5000;
                    var e = new Engine { S = Settings.CreateDefault(), DryRun = true, Clock = () => t };
                    e.S.FreezeCursor = false;
                    // 拇指落在底边缘中段 (900, 1250)，静止等待默认 400ms 呼出
                    FeedContacts(e, 0, 900, 1250);
                    t += 260;
                    e.Tick();
                    if (RadialMenuMode.Active) return false; // 260ms 未满 400ms 不应提前呼出
                    t += 160;
                    e.Tick();
                    if (!RadialMenuMode.Active) return false;

                    // 第二指落板 (700, 700) 并向上滑 160 单位（r ≈ 0.089 落在内环 [0.04, 0.14) 正上扇区 = 复制）
                    FeedContacts(e, 0, 900, 1250, 1, 700, 700);
                    t += 20;
                    FeedContacts(e, 0, 900, 1250, 1, 700, 540);
                    // 食指抬起（拇指仍按住）→ 执行一次且保持打开
                    t += 20;
                    FeedContacts(e, 0, 900, 1250);
                    bool stillOpen = RadialMenuMode.Active;
                    // 拇指抬起 → 关闭
                    t += 20;
                    Feed(e, 0, 0, 0);
                    return stillOpen && !RadialMenuMode.Active && executed.Count == 1 && executed[0] == "通用:复制";
                }
                finally
                {
                    RadialMenuMode.ActionExecuted -= onExec;
                    RadialMenuMode.ResetAll();
                    ForegroundApp.ProcessResolver = null;
                    ForegroundApp.TitleResolver = null;
                }
            }, "长按呼出或内环选择执行失败");

            CheckBool(sb, "圆盘：高手零等待快开 + 外推二级弧选择（窗口→最大化）", () =>
            {
                RadialMenuMode.ResetAll();
                ForegroundApp.ProcessResolver = () => "notepad";
                ForegroundApp.TitleResolver = () => "";
                var executed = new List<string>();
                Action<string, string, ActionSpec> onExec = (p, l, sp) => executed.Add(l);
                RadialMenuMode.ActionExecuted += onExec;
                try
                {
                    long t = 8000;
                    var e = new Engine { S = Settings.CreateDefault(), DryRun = true, Clock = () => t };
                    e.S.FreezeCursor = false;
                    // 拇指刚落到底边缘中段（仅 20ms，未满 240ms）
                    FeedContacts(e, 0, 900, 1250);
                    t += 20;
                    // 第二指立刻落到主区 → 零等待瞬间呼出
                    FeedContacts(e, 0, 900, 1250, 1, 600, 600);
                    if (!RadialMenuMode.Active) return false;

                    // 先向右滑到内环扇区 2（窗口），再继续向右外推到外环 r ≈ 0.20（正右微偏下命中第 3 项：最大化）
                    t += 16;
                    FeedContacts(e, 0, 900, 1250, 1, 760, 600);
                    t += 16;
                    FeedContacts(e, 0, 900, 1250, 1, 960, 650);
                    // 拇指先松手 → 执行当前悬停项并关闭
                    t += 16;
                    FeedContacts(e, 1, 960, 650);
                    return !RadialMenuMode.Active && executed.Count == 1 && executed[0] == "最大化";
                }
                finally
                {
                    RadialMenuMode.ActionExecuted -= onExec;
                    RadialMenuMode.ResetAll();
                    ForegroundApp.ProcessResolver = null;
                    ForegroundApp.TitleResolver = null;
                }
            }, "零等待快开或二级外环执行失败");

            CheckBool(sb, "圆盘：中心死区松手安全取消", () =>
            {
                RadialMenuMode.ResetAll();
                ForegroundApp.ProcessResolver = () => "notepad";
                var executed = new List<string>();
                Action<string, string, ActionSpec> onExec = (p, l, sp) => executed.Add(l);
                RadialMenuMode.ActionExecuted += onExec;
                try
                {
                    long t = 10000;
                    var e = new Engine { S = Settings.CreateDefault(), DryRun = true, Clock = () => t };
                    e.S.FreezeCursor = false;
                    FeedContacts(e, 0, 900, 1250);
                    t += 420;
                    e.Tick();
                    FeedContacts(e, 0, 900, 1250, 1, 700, 700);
                    t += 20;
                    FeedContacts(e, 0, 900, 1250, 1, 710, 705); // 位移极小，仍在死区内
                    t += 20;
                    Feed(e, 0, 0, 0);
                    return !RadialMenuMode.Active && executed.Count == 0;
                }
                finally
                {
                    RadialMenuMode.ActionExecuted -= onExec;
                    RadialMenuMode.ResetAll();
                    ForegroundApp.ProcessResolver = null;
                }
            }, "中心死区未正确取消");

            CheckBool(sb, "圆盘：底边缘快速横划不触发圆盘，仍走 B.left", () =>
            {
                RadialMenuMode.ResetAll();
                long t = 12000;
                var fired = Play(e =>
                {
                    Feed(e, 1, 900, 1260);
                    t += 20;
                    Feed(e, 1, 780, 1258);
                    t += 20;
                    Feed(e, 1, 600, 1258);
                    t += 20;
                    Feed(e, 0, 0, 0);
                }, clock: () => t);
                return !RadialMenuMode.Active && fired.Count == 1 && fired[0] == "B.left";
            }, "底边缘快速横划与圆盘冲突");

            CheckBool(sb, "圆盘：底边缘滑动到一半停顿 600ms 绝不复燃呼出", () =>
            {
                RadialMenuMode.ResetAll();
                long t = 14000;
                var e = new Engine { S = Settings.CreateDefault(), DryRun = true, Clock = () => t };
                e.S.FreezeCursor = false;
                FeedContacts(e, 0, 900, 1250);
                t += 30;
                FeedContacts(e, 0, 840, 1250); // 横向移动 dx = 0.033 >= 0.015 → 拉黑本次周期
                t += 30;
                FeedContacts(e, 0, 838, 1250); // 后续减速停顿
                t += 600;
                e.Tick();
                bool openedMidSwipe = RadialMenuMode.Active;
                Feed(e, 0, 0, 0);
                return !openedMidSwipe;
            }, "底边缘滑动中途停顿后错误复燃呼出圆盘");

            CheckBool(sb, "圆盘：从主区滑入底边缘静止 600ms 不呼出", () =>
            {
                RadialMenuMode.ResetAll();
                long t = 16000;
                var e = new Engine { S = Settings.CreateDefault(), DryRun = true, Clock = () => t };
                e.S.FreezeCursor = false;
                FeedContacts(e, 0, 900, 600);  // 主区起手
                t += 30;
                FeedContacts(e, 0, 900, 1250); // 滑入底边缘
                t += 600;
                e.Tick();
                bool opened = RadialMenuMode.Active;
                Feed(e, 0, 0, 0);
                return !opened;
            }, "非底边缘首发触点滑入底边后误呼出圆盘");

            CheckBool(sb, "圆盘：仅双指落板模式（单指停 1 秒不弹，第二指落板秒开）", () =>
            {
                RadialMenuMode.ResetAll();
                long t = 18000;
                var e = new Engine { S = Settings.CreateDefault(), DryRun = true, Clock = () => t };
                e.S.FreezeCursor = false;
                e.S.Radial.TwoFingerOnly = true;
                FeedContacts(e, 0, 900, 1250);
                t += 1000;
                e.Tick();
                bool openedSingle = RadialMenuMode.Active;
                t += 20;
                FeedContacts(e, 0, 900, 1250, 1, 600, 600); // 第二指落板
                bool openedTwo = RadialMenuMode.Active;
                Feed(e, 0, 0, 0);
                RadialMenuMode.ResetAll();
                return !openedSingle && openedTwo;
            }, "仅双指落板模式行为不符合预期");

            sb.AppendLine();
            sb.AppendLine("结果：通过 " + _pass + " 项，失败 " + _fail + " 项");

            string path = Path.Combine(AppContext.BaseDirectory, "selftest.txt");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        private sealed class FakeTarget : IWindowTarget
        {
            public int ScreenWidth { get { return 1000; } }
            public int ScreenHeight { get { return 1000; } }
            public int Captures;
            public int Moves;
            public int LastX = -1, LastY = -1;

            // 假窗口：拖动时跟着 Move 更新，供“指针跟随窗口”的用例读回
            public int WinX = 100, WinY = 100, WinW = 600, WinH = 400;

            public bool TryCapture(out IntPtr hwnd, out int x, out int y)
            {
                Captures++;
                hwnd = new IntPtr(123);
                x = WinX;
                y = WinY;
                return true;
            }

            public void Move(IntPtr hwnd, int x, int y)
            {
                Moves++;
                LastX = x;
                LastY = y;
                WinX = x;
                WinY = y;
            }

            public SnapZone PendingZone = SnapZone.None;
            public SnapZone AppliedZone = SnapZone.None;
            public int SnapApplies;

            public int CycleCalls, MaxCalls;
            public IntPtr Current = new IntPtr(456);
            public int CursorX0 = 300, CursorY0 = 300;
            public int SetCursorCalls;
            public int LastCursorX = -1, LastCursorY = -1;
            public int MouseDowns, MouseUps, MouseMoves;
            public int MiddleMouseDowns, MiddleMouseUps;
            public int LastMouseX = -1, LastMouseY = -1;

            public bool TryCurrent(out IntPtr hwnd) { hwnd = Current; return true; }
            public bool CycleWindow(IntPtr hwnd) { CycleCalls++; return true; }
            public bool MaximizeWindow(IntPtr hwnd) { MaxCalls++; return true; }
            public bool TryGetCursor(out int x, out int y) { x = CursorX0; y = CursorY0; return true; }

            public bool TryGetVirtualScreen(out int x, out int y, out int width, out int height)
            {
                x = 0;
                y = 0;
                width = ScreenWidth;
                height = ScreenHeight;
                return true;
            }

            public bool TryGetWindowRect(IntPtr hwnd, out int x, out int y, out int width, out int height)
            {
                x = WinX;
                y = WinY;
                width = WinW;
                height = WinH;
                return true;
            }

            public void SetCursor(int x, int y) { SetCursorCalls++; LastCursorX = x; LastCursorY = y; }

            public void MouseDown() { MouseDowns++; }
            public void MouseMoveTo(int x, int y) { MouseMoves++; LastMouseX = x; LastMouseY = y; }
            public void MouseUp() { MouseUps++; }
            public void MiddleMouseDown() { MiddleMouseDowns++; }
            public void MiddleMouseUp() { MiddleMouseUps++; }

            public SnapZone EvaluateSnap(IntPtr hwnd) { return PendingZone; }

            public void ApplySnap(IntPtr hwnd, SnapZone zone)
            {
                SnapApplies++;
                AppliedZone = zone;

                // 模拟吸附后的窗口几何（1000×1000 假屏幕）
                switch (zone)
                {
                    case SnapZone.Left: WinX = 0; WinY = 0; WinW = 500; WinH = 1000; break;
                    case SnapZone.Right: WinX = 500; WinY = 0; WinW = 500; WinH = 1000; break;
                    case SnapZone.Maximize: WinX = 0; WinY = 0; WinW = 1000; WinH = 1000; break;
                }
            }
        }

        private static void CheckBool(StringBuilder sb, string name, Func<bool> test, string detail)
        {
            bool ok = false;
            string extra = "";
            try { ok = test(); }
            catch (Exception ex) { extra = " 异常:" + ex.Message; }
            if (ok) _pass++; else _fail++;
            sb.AppendLine((ok ? "[PASS] " : "[FAIL] ") + name);
            if (!ok) sb.AppendLine("        " + detail + extra);
        }

        private static void FeedList(Engine e, int cc, params double[] xy)
        {
            var list = new List<Contact>();
            for (int i = 0; i + 1 < xy.Length && list.Count < cc; i += 2)
                list.Add(new Contact { Id = i / 2, X = xy[i], Y = xy[i + 1] });
            e.OnSample(list, cc, MAX_X, MAX_Y);
        }

        /// <summary>显式指定触点 ID 的喂法：三元组 (id, x, y)，用来模拟“某一根手指抬起、别的还按着”。</summary>
        private static void FeedContacts(Engine e, params double[] idXy)
        {
            var list = new List<Contact>();
            for (int i = 0; i + 2 < idXy.Length; i += 3)
                list.Add(new Contact { Id = (int)idXy[i], X = idXy[i + 1], Y = idXy[i + 2] });
            e.OnSample(list, list.Count, MAX_X, MAX_Y);
        }

        /// <summary>两指一起沿线段走（两指间距固定 120 单位），每次 10 点。</summary>
        private static void TwoPath(Engine e, double x0, double y0, double x1, double y1)
        {
            const int Steps = 12;
            for (int i = 0; i <= Steps; i++)
            {
                double t = (double)i / Steps;
                double x = x0 + (x1 - x0) * t;
                double y = y0 + (y1 - y0) * t;
                FeedContacts(e, 0, x - 60, y, 1, x + 60, y);
            }
        }

        private static void TwoCircle(Engine e, double cx, double cy, double r)
        {
            const int Steps = 40;
            for (int i = 0; i <= Steps; i++)
            {
                double a = i / (double)Steps * Math.PI * 2;
                double x = cx + Math.Cos(a) * r;
                double y = cy + Math.Sin(a) * r * 0.75;
                FeedContacts(e, 0, x - 60, y, 1, x + 60, y);
            }
        }

        private static void FeedSpread3(Engine e, double cx, double cy, double radius)
        {
            var list = new List<Contact>();
            for (int i = 0; i < 3; i++)
            {
                double a = i * 2 * Math.PI / 3;
                list.Add(new Contact { Id = i, X = cx + Math.Cos(a) * radius, Y = cy + Math.Sin(a) * radius });
            }
            e.OnSample(list, 3, MAX_X, MAX_Y);
        }

        private static void FeedSpread(Engine e, double cx, double cy, double radius)
        {
            var list = new List<Contact>();
            for (int i = 0; i < 5; i++)
            {
                double a = i * 2 * Math.PI / 5;
                list.Add(new Contact { Id = i, X = cx + Math.Cos(a) * radius, Y = cy + Math.Sin(a) * radius });
            }
            e.OnSample(list, 5, MAX_X, MAX_Y);
        }

        private static void Hold(Engine e, double x, double y, int samples, ref long t, long step)
        {
            for (int i = 0; i < samples; i++) { t += step; Feed(e, 1, x, y); }
        }

        private static void Lift(Engine e, ref long t, long step)
        {
            t += step;
            Feed(e, 0, 0, 0);
        }

        private static void Feed(Engine e, int count, double x, double y)
        {
            Feed(e, count, x, y, MAX_X, MAX_Y);
        }

        private static void Feed(Engine e, int count, double x, double y, int maxX, int maxY)
        {
            var list = new List<Contact>();
            for (int i = 0; i < count; i++) list.Add(new Contact { Id = i, X = x, Y = y });
            e.OnSample(list, count, maxX, maxY);
        }

        private static List<string> Play(Action<Engine> script, Action<Settings> setup = null, Func<long> clock = null, bool dry = true)
        {
            var e = new Engine { S = Settings.CreateDefault(), DryRun = dry };
            e.S.FreezeCursor = false;
            if (setup != null) setup(e.S);
            if (clock != null) e.Clock = clock;
            var fired = new List<string>();
            e.Fired += (key, spec) => fired.Add(key);
            script(e);
            return fired;
        }

        private static void Check(StringBuilder sb, string name, List<string> actual, string[] expected)
        {
            bool ok = actual.Count == expected.Length;
            if (ok)
                for (int i = 0; i < expected.Length; i++)
                    if (actual[i] != expected[i]) { ok = false; break; }

            if (ok) _pass++; else _fail++;

            sb.AppendLine((ok ? "[PASS] " : "[FAIL] ") + name);
            if (!ok)
            {
                sb.AppendLine("        期望 " + expected.Length + " 次 [" + string.Join(",", expected) + "]");
                sb.AppendLine("        实际 " + actual.Count + " 次 [" + string.Join(",", actual) + "]");
            }
        }
    }
}
