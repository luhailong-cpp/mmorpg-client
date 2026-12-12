#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Google.Protobuf;

namespace MmorpgClient.Table
{
    /// <summary>
    /// 把几行配置临时写进客户端配置表，<see cref="Restore"/> 时还原。服务端只发行 ID，展示文字都来自本地配置表
    /// （见 Assets/Scripts/Proto/TableText/），单测和编辑器界面验收用它准备文字，不往协议对象里塞名字。
    /// </summary>
    public sealed class TableRowOverlay
    {
        private readonly Stack<Action> _restore = new Stack<Action>();

        /// <summary>写入 <paramref name="message"/> 引用的表行，原样返回 message，便于在构造协议对象的地方就地使用。</summary>
        public TMessage Describe<TMessage>(TMessage message, params IMessage[] rows)
        {
            Add(rows);
            return message;
        }

        /// <summary>同 ID 的行按字段合并（只写了名字就只改名字），没有的行新增。行类型 <c>ItemTable</c> 对应 <c>ItemTableManager</c>。</summary>
        public void Add(params IMessage[] rows)
        {
            foreach (IMessage row in rows) AddRow(row);
        }

        public void Restore()
        {
            while (_restore.Count > 0) _restore.Pop()();
        }

        private void AddRow(IMessage row)
        {
            Type managerType = typeof(TableRowOverlay).Assembly.GetType(
                typeof(TableRowOverlay).Namespace + "." + row.Descriptor.Name + "Manager", throwOnError: true);
            object manager = managerType.GetProperty("Instance").GetValue(null);
            MethodInfo load = managerType.GetMethod("LoadFromBytes", new[] { typeof(byte[]) });
            var container = (IMessage)managerType.GetProperty("Container").GetValue(manager);
            byte[] previous = container.ToByteArray();
            _restore.Push(() => load.Invoke(manager, new object[] { previous }));

            IMessage merged = container.Descriptor.Parser.ParseFrom(previous);
            var mergedRows = (IList)merged.Descriptor.FindFieldByName("data").Accessor.GetValue(merged);
            IMessage existing = mergedRows.Cast<IMessage>().FirstOrDefault(candidate => RowId(candidate).Equals(RowId(row)));
            if (existing == null) mergedRows.Add(row);
            else existing.MergeFrom(row.ToByteArray());
            load.Invoke(manager, new object[] { merged.ToByteArray() });
        }

        private static object RowId(IMessage row) => row.Descriptor.FindFieldByName("id").Accessor.GetValue(row);
    }
}
#endif
